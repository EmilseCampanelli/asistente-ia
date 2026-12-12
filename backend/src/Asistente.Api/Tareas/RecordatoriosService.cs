using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.WhatsApp;
using Asistente.Api.Taller;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Tareas;

/// <summary>
/// Recordatorios de service (spec 003, T-07). Una vez por día a partir de las 10:00 de la zona del taller: a los vehículos con
/// <c>ultimo_service + intervalo_meses &lt;= hoy + dias_anticipacion_service</c>, sin recordatorio en los últimos
/// <c>dias_entre_recordatorios</c>, de contactos que aceptaron avisos y no se dieron de baja, les manda la plantilla
/// <c>recordatorio_service</c> (<see cref="ClienteWhatsApp.EnviarPlantilla"/> vuelve a chequear consentimiento).
/// El vehículo sin service registrado no se avisa (no hay fecha para calcular).
/// El reloj se mira una vez por hora; <c>ultimo_recordatorio_en</c> se reserva con un UPDATE condicional antes de enviar,
/// así que correrla varias veces el mismo día (o con dos instancias) no duplica avisos. Si el envío falla, se libera la reserva
/// y se reintenta en la próxima hora.
/// </summary>
public class RecordatoriosService(IServiceScopeFactory scopes, TimeProvider reloj, ILogger<RecordatoriosService> log) : BackgroundService
{
    public const string PlantillaRecordatorio = "recordatorio_service";
    public const string PrefijoBotonTurno = "service_turno:";
    public const string PrefijoBotonHecho = "service_hecho:";
    public static readonly TimeSpan Intervalo = TimeSpan.FromHours(1);
    public static readonly TimeOnly HoraInicio = new(10, 0);
    public static readonly TimeOnly HoraFin = new(20, 0);
    public const int AnticipacionPorDefecto = 7;
    public const int DiasEntrePorDefecto = 30;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var temporizador = new PeriodicTimer(Intervalo, reloj);
        try
        {
            do
            {
                try { await Recordar(ct); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Un error pasajero (por ejemplo la base caída) no frena la tarea: se reintenta en la próxima hora.
                    log.LogError("No se pudieron enviar los recordatorios de service: {Error}", ex.GetType().Name);
                }
            }
            while (await temporizador.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    /// <summary>Una pasada sobre todos los talleres activos. Devuelve cuántos recordatorios se enviaron.</summary>
    public async Task<int> Recordar(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var whatsApp = scope.ServiceProvider.GetRequiredService<ClienteWhatsApp>();

        var talleres = await db.Negocios.AsNoTracking().Where(n => n.Tipo == "taller" && n.Activo).ToListAsync(ct);
        var enviados = 0;
        foreach (var taller in talleres)
        {
            try { enviados += await RecordarTaller(db, whatsApp, taller, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError("Falló el recordatorio de service del negocio {NegocioId}: {Error}", taller.Id, ex.GetType().Name);
            }
        }
        if (enviados > 0) log.LogInformation("Recordatorios de service enviados: {Cantidad}", enviados);
        return enviados;
    }

    private async Task<int> RecordarTaller(AppDbContext db, ClienteWhatsApp whatsApp, Negocio taller, CancellationToken ct)
    {
        var ahoraUtc = reloj.GetUtcNow();
        var local = TimeZoneInfo.ConvertTime(ahoraUtc, Zona(taller)).DateTime;
        var hora = TimeOnly.FromDateTime(local);
        if (hora < HoraInicio || hora >= HoraFin) return 0;

        var hoy = DateOnly.FromDateTime(local);
        var (anticipacion, diasEntre) = LeerConfig(taller);
        var limiteService = hoy.AddDays(anticipacion);
        var ahora = ahoraUtc.UtcDateTime;
        var desde = ahora.AddDays(-diasEntre);

        var candidatos = await db.Vehiculos.AsNoTracking().Include(v => v.Contacto)
            .Where(v => v.NegocioId == taller.Id && v.UltimoService != null
                && v.Contacto!.AceptaAvisos && v.Contacto.BajaEn == null
                && (v.UltimoRecordatorioEn == null || v.UltimoRecordatorioEn <= desde))
            .ToListAsync(ct);

        var enviados = 0;
        foreach (var v in candidatos)
        {
            if (v.UltimoService!.Value.AddMonths(v.IntervaloMeses) > limiteService) continue;

            // Reserva: solo una pasada (o instancia) se queda con el vehículo.
            var reservado = await db.Vehiculos
                .Where(x => x.Id == v.Id && (x.UltimoRecordatorioEn == null || x.UltimoRecordatorioEn <= desde))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.UltimoRecordatorioEn, ahora), ct);
            if (reservado == 0) continue;

            var enviado = false;
            try
            {
                var descripcion = Descripcion(v);
                enviado = await whatsApp.EnviarPlantilla(taller, v.Contacto!.Telefono, PlantillaRecordatorio, [descripcion],
                    payloadsBotones: [PrefijoBotonTurno + v.Id, PrefijoBotonHecho + v.Id], ct: ct) is not null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning("No se pudo enviar el recordatorio de service del negocio {NegocioId}: {Error}", taller.Id, ex.GetType().Name);
            }

            if (enviado) enviados++;
            else
                // No salió: se libera la reserva (si nadie la cambió) para reintentar en la próxima pasada.
                await db.Vehiculos.Where(x => x.Id == v.Id && x.UltimoRecordatorioEn == ahora)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.UltimoRecordatorioEn, v.UltimoRecordatorioEn), CancellationToken.None);
        }
        return enviados;
    }

    public static string Descripcion(Vehiculo v)
    {
        var modelo = string.Join(' ', new[] { v.Marca, v.Modelo }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return modelo.Length > 0 ? $"{modelo} ({v.Patente})" : v.Patente;
    }

    private static TimeZoneInfo Zona(Negocio negocio)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(negocio.ZonaHoraria); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }

    private static (int Anticipacion, int DiasEntre) LeerConfig(Negocio negocio)
    {
        int anticipacion = AnticipacionPorDefecto, diasEntre = DiasEntrePorDefecto;
        try
        {
            using var doc = JsonDocument.Parse(negocio.Config);
            if (doc.RootElement.TryGetProperty("dias_anticipacion_service", out var a) && a.TryGetInt32(out var na) && na is >= 0 and <= 365)
                anticipacion = na;
            if (doc.RootElement.TryGetProperty("dias_entre_recordatorios", out var d) && d.TryGetInt32(out var nd) && nd is >= 1 and <= 365)
                diasEntre = nd;
        }
        catch (JsonException) { }
        return (anticipacion, diasEntre);
    }
}
