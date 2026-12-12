using System.Net;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo.WhatsApp;
using Asistente.Api.Taller;
using Asistente.Api.Tareas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asistente.Tests;

/// <summary>
/// T-07: recordatorios de service con los datos de prueba del taller. Reloj fijo (las fechas de los datos de prueba se
/// corren 6 meses para que sigan siendo relativas a "hoy"), Postgres real y WhatsApp simulado (el envío queda en mensajes).
/// </summary>
[Collection("postgres")]
public class TallerRecordatoriosTests(PostgresFixture postgres) : IAsyncLifetime
{
    // 10:00 en Argentina (UTC-3). Los datos de prueba tienen "hoy" en 2026-12-16; acá se corren 6 meses.
    private static readonly DateTimeOffset Ahora = new(2027, 6, 16, 13, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Hoy = new(2027, 6, 16);

    // Vehículos de prueba (por posición 1 a 15) que deben recibir aviso con 7 días de anticipación.
    private static readonly int[] Corresponden = [1, 2, 3, 5, 10, 11, 14];

    private class RelojFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }

    private class MetaRechaza : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
    }

    public async Task InitializeAsync() => await Restaurar();

    public async Task DisposeAsync() => await Restaurar();

    /// <summary>Deja los vehículos, contactos y config del taller como en la semilla y borra los avisos que mandó la tarea.</summary>
    private async Task Restaurar()
    {
        await using var db = postgres.CrearContexto();
        var avisos = (await db.Mensajes.AsNoTracking().Where(m => m.NegocioId == AppDbContext.TallerId && m.Tipo == "plantilla")
            .Select(m => new { m.Id, m.Contenido }).ToListAsync()).Where(m => m.Contenido.Contains("recordatorio_service")).Select(m => m.Id).ToList();
        await db.Mensajes.Where(m => avisos.Contains(m.Id)).ExecuteDeleteAsync();
        await db.Negocios.Where(n => n.Id == AppDbContext.TallerId).ExecuteUpdateAsync(n => n.SetProperty(x => x.Config, DatosPruebaTaller.ConfigTaller));
        await db.Contactos.Where(c => c.NegocioId == AppDbContext.TallerId && DatosPruebaTaller.Clientes().Select(x => x.Id).Contains(c.Id))
            .ExecuteUpdateAsync(c => c.SetProperty(x => x.AceptaAvisos, true).SetProperty(x => x.BajaEn, (DateTime?)null));
        for (var i = 1; i <= DatosPruebaTaller.Vehiculos.Length; i++)
        {
            var v = DatosPruebaTaller.Vehiculos[i - 1];
            var id = DatosPruebaTaller.IdVehiculo(i);
            await db.Vehiculos.Where(x => x.Id == id).ExecuteUpdateAsync(x => x
                .SetProperty(y => y.UltimoService, v.UltimoService)
                .SetProperty(y => y.IntervaloMeses, v.Intervalo)
                .SetProperty(y => y.UltimoRecordatorioEn, (DateTime?)null));
        }
    }

    /// <summary>Los datos de prueba, con las fechas corridas 6 meses (la semilla es de diciembre de 2026).</summary>
    private async Task CorrerFechasDePrueba()
    {
        await using var db = postgres.CrearContexto();
        for (var i = 1; i <= DatosPruebaTaller.Vehiculos.Length; i++)
        {
            var corrida = DatosPruebaTaller.Vehiculos[i - 1].UltimoService?.AddMonths(6);
            var id = DatosPruebaTaller.IdVehiculo(i);
            await db.Vehiculos.Where(x => x.Id == id).ExecuteUpdateAsync(x => x.SetProperty(y => y.UltimoService, corrida));
        }
    }

    private RecordatoriosService CrearTarea(DateTimeOffset ahora, bool metaFalla = false)
    {
        var reloj = new RelojFijo(ahora);
        var servicios = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseNpgsql(postgres.ConnectionString))
            .AddScoped(sp => new ClienteWhatsApp(
                sp.GetRequiredService<AppDbContext>(),
                metaFalla ? new HttpClient(new MetaRechaza()) { BaseAddress = new Uri("https://meta.invalido.test/") } : new HttpClient(),
                Options.Create(new OpcionesWhatsApp { Modo = metaFalla ? "real" : "simulado", Token = "token-de-prueba" }),
                reloj, NullLogger<ClienteWhatsApp>.Instance))
            .BuildServiceProvider();
        return new RecordatoriosService(servicios.GetRequiredService<IServiceScopeFactory>(), reloj, NullLogger<RecordatoriosService>.Instance);
    }

    private async Task<int[]> Avisados()
    {
        await using var db = postgres.CrearContexto();
        var ids = Enumerable.Range(1, DatosPruebaTaller.Vehiculos.Length).ToDictionary(i => DatosPruebaTaller.IdVehiculo(i), i => i);
        var avisados = await db.Vehiculos.AsNoTracking()
            .Where(v => v.NegocioId == AppDbContext.TallerId && v.UltimoRecordatorioEn != null).Select(v => v.Id).ToListAsync();
        return avisados.Where(ids.ContainsKey).Select(id => ids[id]).Order().ToArray();
    }

    /// <summary>Fecha del último recordatorio de cada vehículo de prueba (por posición).</summary>
    private async Task<Dictionary<int, DateTime?>> Marcas()
    {
        await using var db = postgres.CrearContexto();
        var filas = await db.Vehiculos.AsNoTracking().Where(v => v.NegocioId == AppDbContext.TallerId)
            .Select(v => new { v.Id, v.UltimoRecordatorioEn }).ToListAsync();
        return Enumerable.Range(1, DatosPruebaTaller.Vehiculos.Length)
            .ToDictionary(i => i, i => filas.Single(f => f.Id == DatosPruebaTaller.IdVehiculo(i)).UltimoRecordatorioEn);
    }

    private async Task<List<string>> Plantillas()
    {
        await using var db = postgres.CrearContexto();
        var contenidos = await db.Mensajes.AsNoTracking()
            .Where(m => m.NegocioId == AppDbContext.TallerId && m.Tipo == "plantilla").Select(m => m.Contenido).ToListAsync();
        return contenidos.Where(c => c.Contains("recordatorio_service")).ToList();
    }

    [Fact]
    public async Task Avisa_solo_a_los_vehiculos_que_corresponde()
    {
        await CorrerFechasDePrueba();

        await CrearTarea(Ahora).Recordar(CancellationToken.None);

        Assert.Equal(Corresponden, await Avisados());
        var mensajes = await Plantillas();
        Assert.Equal(Corresponden.Length, mensajes.Count);
        Assert.Contains(mensajes, c => c.Contains("Fiat Cronos (ABC123)") && c.Contains("\"boton\": true"));
        // El vehículo sin service registrado (ABC129) y los al día no reciben nada.
        Assert.DoesNotContain(mensajes, c => c.Contains("ABC129") || c.Contains("ABC126"));
    }

    [Fact]
    public async Task No_repite_antes_de_30_dias_y_si_despues()
    {
        await CorrerFechasDePrueba();
        await CrearTarea(Ahora).Recordar(CancellationToken.None);
        var primeras = await Marcas();

        // Misma pasada, una hora y 29 días después: los avisados no se tocan ni reciben otro mensaje.
        // (El vehículo 12 recién vence dentro de ese lapso y es el único que puede sumarse; no es de los avisados.)
        await CrearTarea(Ahora).Recordar(CancellationToken.None);
        await CrearTarea(Ahora.AddHours(1)).Recordar(CancellationToken.None);
        await CrearTarea(Ahora.AddDays(29)).Recordar(CancellationToken.None);
        var despues = await Marcas();
        foreach (var i in Corresponden) Assert.Equal(primeras[i], despues[i]);
        Assert.Equal(Corresponden.Length + 1, (await Plantillas()).Count);

        // A los 30 días vuelve a avisar a los que siguen sin hacer el service.
        await CrearTarea(Ahora.AddDays(30)).Recordar(CancellationToken.None);
        var treinta = await Marcas();
        foreach (var i in Corresponden) Assert.Equal(Ahora.AddDays(30).UtcDateTime, treinta[i]);
    }

    [Fact]
    public async Task No_avisa_a_quien_no_acepto_avisos_ni_a_quien_se_dio_de_baja()
    {
        await CorrerFechasDePrueba();
        await using (var db = postgres.CrearContexto())
        {
            // Vehículo 2 es del cliente 2; vehículo 3, del cliente 3.
            await db.Contactos.Where(c => c.Id == DatosPruebaTaller.IdCliente(2)).ExecuteUpdateAsync(c => c.SetProperty(x => x.AceptaAvisos, false));
            await db.Contactos.Where(c => c.Id == DatosPruebaTaller.IdCliente(3)).ExecuteUpdateAsync(c => c.SetProperty(x => x.BajaEn, Ahora.UtcDateTime.AddDays(-1)));
        }

        await CrearTarea(Ahora).Recordar(CancellationToken.None);

        Assert.Equal(Corresponden.Where(i => i is not (2 or 3)).ToArray(), await Avisados());
    }

    [Fact]
    public async Task Solo_corre_en_horario_de_dia_en_la_zona_del_taller()
    {
        await CorrerFechasDePrueba();

        Assert.Equal(0, await CrearTarea(Ahora.AddMinutes(-1)).Recordar(CancellationToken.None));        // 09:59
        Assert.Equal(0, await CrearTarea(Ahora.AddHours(10)).Recordar(CancellationToken.None));          // 20:00
        Assert.Empty(await Avisados());

        await CrearTarea(Ahora.AddHours(3)).Recordar(CancellationToken.None);                             // 13:00
        Assert.Equal(Corresponden, await Avisados());
    }

    [Fact]
    public async Task Respeta_la_config_del_taller_y_el_intervalo_del_vehiculo()
    {
        await CorrerFechasDePrueba();
        await using (var db = postgres.CrearContexto())
        {
            await db.Negocios.Where(n => n.Id == AppDbContext.TallerId).ExecuteUpdateAsync(n => n.SetProperty(x => x.Config,
                """{"dias_anticipacion_service":0,"dias_entre_recordatorios":10,"intervalo_service_meses_default":6}"""));
            // Vehículo 4: service 15/11 (corrido, 15/05/2027) con intervalo de 1 mes venció el 15/06/2027 (ayer).
            await db.Vehiculos.Where(v => v.Id == DatosPruebaTaller.IdVehiculo(4))
                .ExecuteUpdateAsync(v => v.SetProperty(x => x.IntervaloMeses, (short)1));
        }

        await CrearTarea(Ahora).Recordar(CancellationToken.None);

        // Sin anticipación, el 2 (vence el 20/06) todavía no; el 4 sí por su intervalo propio.
        Assert.Equal(new[] { 1, 3, 4, 5, 10, 11, 14 }, await Avisados());

        // Con 10 días entre avisos: a los 9 no repite y a los 10 sí.
        var primeras = await Marcas();
        await CrearTarea(Ahora.AddDays(9)).Recordar(CancellationToken.None);
        Assert.Equal(primeras[1], (await Marcas())[1]);
        await CrearTarea(Ahora.AddDays(10)).Recordar(CancellationToken.None);
        Assert.Equal(Ahora.AddDays(10).UtcDateTime, (await Marcas())[1]);
    }

    [Fact]
    public async Task Si_el_envio_falla_no_marca_el_recordatorio_y_no_tumba_la_tarea()
    {
        await CorrerFechasDePrueba();

        var enviados = await CrearTarea(Ahora, metaFalla: true).Recordar(CancellationToken.None);

        Assert.Equal(0, enviados);
        Assert.Empty(await Avisados());
        Assert.Empty(await Plantillas());

        // Cuando Meta vuelve, el próximo intento sí avisa.
        await CrearTarea(Ahora.AddHours(1)).Recordar(CancellationToken.None);
        Assert.Equal(Corresponden, await Avisados());
    }
}
