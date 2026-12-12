using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Asistente.Api.Padel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asistente.Tests;

/// <summary>Casos 8 y 9 de la spec 002: botón "Lo quiero" con concurrencia real contra Postgres. WhatsApp simulado.</summary>
[Collection("postgres")]
public class PadelBotonesTests(PostgresFixture postgres)
{
    private class AlertasFalsas : IAlertasStaff
    {
        private int _llamadas;
        public int Llamadas => _llamadas;
        public List<string> Textos { get; } = [];
        public Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct)
        {
            Interlocked.Increment(ref _llamadas);
            lock (Textos) Textos.Add(texto);
            return Task.CompletedTask;
        }
    }

    // Un contexto, un cliente de WhatsApp y un manejador por intento, como en un scope real por mensaje.
    private async Task<bool> Tocar(int jugador, Guid turnoId, AlertasFalsas alertas, string? payload = null)
    {
        await using var db = postgres.CrearContexto();
        var reloj = TimeProvider.System;
        var wa = new ClienteWhatsApp(db, new HttpClient(), Options.Create(new OpcionesWhatsApp { Modo = "simulado" }), reloj, NullLogger<ClienteWhatsApp>.Instance);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Panel:Url"] = "https://panel.prueba" }).Build();
        var manejador = new BotonesPadel(db, wa, alertas, config, reloj, NullLogger<BotonesPadel>.Instance);
        var club = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        var contacto = await db.Contactos.SingleAsync(c => c.Id == DatosPruebaPadel.IdJugador(jugador));
        // Como el webhook: el toque del botón se guarda antes de procesarse y abre la ventana de 24 h.
        db.Mensajes.Add(new Mensaje
        {
            Id = Guid.NewGuid(), NegocioId = club.Id, Telefono = contacto.Telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}",
            Tipo = "boton", Contenido = $"{{\"id\":\"tomar:{turnoId}\"}}", CreadoEn = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return await manejador.Manejar(club, contacto, payload ?? $"tomar:{turnoId}", CancellationToken.None);
    }

    private async Task<Guid> CrearTurno(string estado = "ofrecido", TimeSpan? vence = null, params int[] conOferta)
    {
        await using var db = postgres.CrearContexto();
        var t = new TurnoLiberado
        {
            Id = Guid.NewGuid(), NegocioId = AppDbContext.ClubId, Cancha = "Cancha 2", Fecha = DateOnly.FromDateTime(DateTime.Today.AddDays(3)),
            Hora = new TimeOnly(20, 0), Estado = estado, VenceEn = DateTime.UtcNow + (vence ?? TimeSpan.FromHours(2)), CreadoEn = DateTime.UtcNow
        };
        db.TurnosLiberados.Add(t);
        db.Ofertas.AddRange(conOferta.Select(n => new Oferta { TurnoLiberadoId = t.Id, ContactoId = DatosPruebaPadel.IdJugador(n), EnviadoEn = DateTime.UtcNow }));
        await db.SaveChangesAsync();
        return t.Id;
    }

    private async Task<string?> UltimoTexto(int jugador)
    {
        await using var db = postgres.CrearContexto();
        var m = await db.Mensajes.AsNoTracking()
            .Where(x => x.NegocioId == AppDbContext.ClubId && x.Telefono == DatosPruebaPadel.TelefonoJugador(jugador) && x.Rol == "bot")
            .OrderByDescending(x => x.CreadoEn).FirstOrDefaultAsync();
        if (m is null) return null;
        using var doc = JsonDocument.Parse(m.Contenido);
        return doc.RootElement.GetProperty("texto").GetString();
    }

    private async Task Limpiar()
    {
        await using var db = postgres.CrearContexto();
        await db.TurnosLiberados.Where(t => t.NegocioId == AppDbContext.ClubId).ExecuteDeleteAsync();
        await db.Mensajes.Where(m => m.NegocioId == AppDbContext.ClubId && m.Rol == "bot").ExecuteDeleteAsync();
    }

    [Fact]
    public async Task Caso8_diez_intentos_en_paralelo_dejan_un_solo_ganador()
    {
        await Limpiar();
        var jugadores = Enumerable.Range(1, 10).ToArray();
        var turno = await CrearTurno(conOferta: jugadores);
        var alertas = new AlertasFalsas();
        var salida = new TaskCompletionSource();

        // Todos arrancan juntos; cada uno con su propia conexión a Postgres.
        var intentos = jugadores.Select(j => Task.Run(async () => { await salida.Task; return await Tocar(j, turno, alertas); })).ToArray();
        salida.SetResult();
        var resultados = await Task.WhenAll(intentos);

        Assert.All(resultados, Assert.True);
        await using var db = postgres.CrearContexto();
        var guardado = await db.TurnosLiberados.AsNoTracking().SingleAsync(t => t.Id == turno);
        Assert.Equal("tomado", guardado.Estado);
        var ganador = jugadores.Single(j => DatosPruebaPadel.IdJugador(j) == guardado.TomadoPor);

        var textos = new List<string?>();
        foreach (var j in jugadores) textos.Add(await UltimoTexto(j));
        Assert.Equal(BotonesPadel.TextoTomado, textos[ganador - 1]);
        Assert.Equal(9, textos.Count(t => t == BotonesPadel.TextoOcupado));
        Assert.Equal(1, textos.Count(t => t == BotonesPadel.TextoTomado));
        Assert.Equal(1, alertas.Llamadas);
        Assert.Contains("Cancha 2", alertas.Textos[0]);
        await Limpiar();
    }

    [Fact]
    public async Task Varias_rondas_de_concurrencia_nunca_dan_mas_de_un_ganador()
    {
        await Limpiar();
        for (var ronda = 0; ronda < 5; ronda++)
        {
            var turno = await CrearTurno(conOferta: Enumerable.Range(1, 10).ToArray());
            var alertas = new AlertasFalsas();
            await Task.WhenAll(Enumerable.Range(1, 10).Select(j => Task.Run(() => Tocar(j, turno, alertas))));
            Assert.Equal(1, alertas.Llamadas);
        }
        await Limpiar();
    }

    [Fact]
    public async Task Quien_lo_toma_dos_veces_recibe_otra_vez_la_confirmacion_sin_nueva_alerta()
    {
        await Limpiar();
        var turno = await CrearTurno(conOferta: [1, 2]);
        var alertas = new AlertasFalsas();

        await Tocar(1, turno, alertas);
        await Tocar(1, turno, alertas);

        Assert.Equal(BotonesPadel.TextoTomado, await UltimoTexto(1));
        Assert.Equal(1, alertas.Llamadas);
        await Limpiar();
    }

    [Fact]
    public async Task Caso9_despues_del_vencimiento_responde_que_ya_no_esta_disponible()
    {
        await Limpiar();
        var turno = await CrearTurno(vence: TimeSpan.FromMinutes(-1), conOferta: [1]);
        var alertas = new AlertasFalsas();

        Assert.True(await Tocar(1, turno, alertas));

        Assert.Equal(BotonesPadel.TextoNoDisponible, await UltimoTexto(1));
        await using var db = postgres.CrearContexto();
        var guardado = await db.TurnosLiberados.AsNoTracking().SingleAsync(t => t.Id == turno);
        Assert.Equal("ofrecido", guardado.Estado);
        Assert.Null(guardado.TomadoPor);
        Assert.Equal(0, alertas.Llamadas);
        await Limpiar();
    }

    [Theory]
    [InlineData("cancelado")]
    [InlineData("vencido")]
    [InlineData("borrador")]
    public async Task Un_turno_que_no_esta_ofrecido_no_se_puede_tomar(string estado)
    {
        await Limpiar();
        var turno = await CrearTurno(estado, conOferta: [1]);

        await Tocar(1, turno, new AlertasFalsas());

        Assert.Equal(BotonesPadel.TextoNoDisponible, await UltimoTexto(1));
        await using var db = postgres.CrearContexto();
        Assert.Equal(estado, (await db.TurnosLiberados.AsNoTracking().SingleAsync(t => t.Id == turno)).Estado);
        await Limpiar();
    }

    [Fact]
    public async Task Quien_no_recibio_la_oferta_no_puede_tomarlo()
    {
        await Limpiar();
        var turno = await CrearTurno(conOferta: [1]);
        var alertas = new AlertasFalsas();

        await Tocar(2, turno, alertas);

        Assert.Equal(BotonesPadel.TextoNoDisponible, await UltimoTexto(2));
        await using var db = postgres.CrearContexto();
        Assert.Equal("ofrecido", (await db.TurnosLiberados.AsNoTracking().SingleAsync(t => t.Id == turno)).Estado);
        Assert.Equal(0, alertas.Llamadas);
        await Limpiar();
    }

    [Fact]
    public async Task Un_turno_inexistente_responde_que_no_esta_disponible()
    {
        await Limpiar();

        Assert.True(await Tocar(1, Guid.NewGuid(), new AlertasFalsas()));

        Assert.Equal(BotonesPadel.TextoNoDisponible, await UltimoTexto(1));
        await Limpiar();
    }

    [Theory]
    [InlineData("otra_cosa")]
    [InlineData("tomar:no-es-un-id")]
    public async Task Los_botones_que_no_son_suyos_no_se_manejan(string payload)
    {
        var alertas = new AlertasFalsas();

        Assert.False(await Tocar(1, Guid.Empty, alertas, payload));
        Assert.Equal(0, alertas.Llamadas);
    }
}
