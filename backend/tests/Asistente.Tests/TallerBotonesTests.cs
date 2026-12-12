using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Alertas;
using Asistente.Api.Nucleo.IA;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Asistente.Api.Taller;
using Asistente.Api.Tareas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asistente.Tests;

/// <summary>
/// T-08: botones "Quiero turno" y "Ya lo hice" del recordatorio de service (casos 1 y 2 de la spec 003).
/// Hoy (reloj fijo) es miércoles 16/12/2026 12:00 en Argentina. Postgres real, WhatsApp simulado o con un doble de Meta.
/// </summary>
[Collection("postgres")]
public class TallerBotonesTests(PostgresFixture postgres) : IAsyncLifetime
{
    private class RelojFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }

    private class ChatFalso(params Func<IList<ChatMessage>, ChatResponse>[] guion) : IChatClient
    {
        public List<List<ChatMessage>> Recibidos { get; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default)
        {
            var copia = messages.ToList();
            Recibidos.Add(copia);
            return Task.FromResult(guion[Math.Min(Recibidos.Count - 1, guion.Length - 1)](copia));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private class AlertasEspia : IAlertasStaff
    {
        public List<string> Textos { get; } = [];
        public Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct)
        {
            Textos.Add(texto);
            return Task.CompletedTask;
        }
    }

    private class MetaEspia : HttpMessageHandler
    {
        public List<string> Cuerpos { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Cuerpos.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct));
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent($"{{\"messages\":[{{\"id\":\"wamid.{Guid.NewGuid():N}\"}}]}}")
            };
        }
    }

    // 16/12/2026 12:00 en Argentina.
    private static readonly RelojFijo Reloj = new(new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero));
    private static readonly DateOnly Hoy = new(2026, 12, 16);
    private readonly List<string> _telefonos = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var db = postgres.CrearContexto();
        var contactos = Enumerable.Range(1, 10).Select(DatosPruebaTaller.IdCliente).ToList();
        await db.Solicitudes.Where(s => contactos.Contains(s.ContactoId)).ExecuteDeleteAsync();
        await db.Mensajes.Where(m => _telefonos.Contains(m.Telefono)).ExecuteDeleteAsync();
        for (var i = 1; i <= DatosPruebaTaller.Vehiculos.Length; i++)
        {
            var original = DatosPruebaTaller.Vehiculos[i - 1].UltimoService;
            var id = DatosPruebaTaller.IdVehiculo(i);
            await db.Vehiculos.Where(v => v.Id == id).ExecuteUpdateAsync(v => v.SetProperty(x => x.UltimoService, original));
        }
    }

    private ClienteWhatsApp WhatsApp(AppDbContext db, HttpMessageHandler? meta = null) =>
        new(db, meta is null ? new HttpClient() : new HttpClient(meta) { BaseAddress = new Uri("https://graph.test/") },
            Options.Create(new OpcionesWhatsApp { Modo = meta is null ? "simulado" : "real", Token = "token-de-prueba" }),
            Reloj, NullLogger<ClienteWhatsApp>.Instance);

    /// <summary>Guarda el toque del botón (abre la ventana de 24 h, como el webhook) y lo procesa con el manejador.</summary>
    private async Task<bool> Tocar(int cliente, string payload)
    {
        await using var db = postgres.CrearContexto();
        var taller = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.TallerId);
        var contacto = await db.Contactos.AsNoTracking().SingleAsync(c => c.Id == DatosPruebaTaller.IdCliente(cliente));
        _telefonos.Add(contacto.Telefono);
        db.Mensajes.Add(new Mensaje
        {
            NegocioId = taller.Id, Telefono = contacto.Telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "boton",
            Contenido = JsonSerializer.Serialize(new { id = payload }), CreadoEn = Reloj.GetUtcNow().UtcDateTime
        });
        await db.SaveChangesAsync();
        var manejador = new BotonesTaller(db, WhatsApp(db), Reloj, NullLogger<BotonesTaller>.Instance);
        return await manejador.Manejar(taller, contacto, payload, CancellationToken.None);
    }

    private async Task<List<string>> TextosBot(int cliente)
    {
        await using var db = postgres.CrearContexto();
        var tel = DatosPruebaTaller.TelefonoCliente(cliente);
        var mensajes = await db.Mensajes.AsNoTracking().Where(m => m.Telefono == tel && m.Rol == "bot").OrderBy(m => m.CreadoEn).ToListAsync();
        return mensajes.Select(m => JsonDocument.Parse(m.Contenido).RootElement.GetProperty("texto").GetString() ?? "").ToList();
    }

    private async Task<DateOnly?> UltimoService(int vehiculo)
    {
        await using var db = postgres.CrearContexto();
        return await db.Vehiculos.AsNoTracking().Where(v => v.Id == DatosPruebaTaller.IdVehiculo(vehiculo)).Select(v => v.UltimoService).SingleAsync();
    }

    [Fact]
    public async Task Quiero_turno_pregunta_el_dia_y_la_IA_sigue_hasta_un_pedido_pendiente_del_vehiculo()
    {
        // Vehículo 1 = ABC123, del cliente 1.
        Assert.True(await Tocar(1, RecordatoriosService.PrefijoBotonTurno + DatosPruebaTaller.IdVehiculo(1)));
        var texto = Assert.Single(await TextosBot(1));
        Assert.Contains("Fiat Cronos (ABC123)", texto);
        Assert.Contains("qué día", texto);

        // El cliente contesta y la IA (doble) ve el texto del botón en el historial y usa la tool con esa patente.
        var chat = new ChatFalso(
            _ => new ChatResponse(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("c1", ToolsTaller.NombreCrearSolicitud,
                new Dictionary<string, object?> { ["fecha"] = "2026-12-17", ["hora"] = "09:30", ["motivo"] = "service", ["patente"] = "ABC123" })])),
            _ => new ChatResponse(new ChatMessage(ChatRole.Assistant, ToolsTaller.TextoAlCliente)));
        await using var db = postgres.CrearContexto();
        var taller = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.TallerId);
        var contacto = await db.Contactos.AsNoTracking().SingleAsync(c => c.Id == DatosPruebaTaller.IdCliente(1));
        var mensaje = new Mensaje
        {
            NegocioId = taller.Id, Telefono = contacto.Telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "texto",
            Contenido = JsonSerializer.Serialize(new { texto = "El jueves a las 9:30" }), CreadoEn = Reloj.GetUtcNow().UtcDateTime.AddMinutes(1)
        };
        db.Mensajes.Add(mensaje);
        await db.SaveChangesAsync();
        var alertas = new AlertasEspia();
        var config = new ConfigurationBuilder().Build();
        var wa = WhatsApp(db, new MetaEspia());
        var ia = new ConversadorIA(db, wa, new DerivadorAHumano(db, wa, alertas, config, Reloj),
            new ServiceCollection().AddSingleton<IChatClient>(chat).BuildServiceProvider(),
            [new VerticalTaller(new ToolsTaller(db, alertas, config, Reloj))],
            Options.Create(new OpcionesIA { Proveedor = "anthropic", Modelo = "modelo-configurado" }), Reloj, NullLogger<ConversadorIA>.Instance);
        await ia.Responder(taller, contacto, mensaje, CancellationToken.None);

        Assert.Contains(chat.Recibidos[0].SelectMany(m => m.Contents).OfType<TextContent>(), t => t.Text.Contains("Fiat Cronos (ABC123)"));
        await using var db2 = postgres.CrearContexto();
        var s = Assert.Single(await db2.Solicitudes.AsNoTracking().Where(x => x.ContactoId == contacto.Id).ToListAsync());
        Assert.Equal("pendiente", s.Estado);
        Assert.Equal(DatosPruebaTaller.IdVehiculo(1), JsonDocument.Parse(s.Detalle).RootElement.GetProperty("vehiculo_id").GetGuid());
        Assert.Single(alertas.Textos);
    }

    [Fact]
    public async Task Ya_lo_hice_deja_el_ultimo_service_en_hoy_y_agradece()
    {
        Assert.NotEqual(Hoy, await UltimoService(1));

        Assert.True(await Tocar(1, RecordatoriosService.PrefijoBotonHecho + DatosPruebaTaller.IdVehiculo(1)));

        Assert.Equal(Hoy, await UltimoService(1));
        Assert.Equal(BotonesTaller.TextoHecho, Assert.Single(await TextosBot(1)));
        // Con el service de hoy, el próximo (6 meses) no entra en la ventana de 7 días: el recordatorio no vuelve a avisar.
        Assert.True(Hoy.AddMonths(6) > Hoy.AddDays(RecordatoriosService.AnticipacionPorDefecto));
    }

    [Fact]
    public async Task Tocar_ya_lo_hice_dos_veces_no_rompe_nada()
    {
        var payload = RecordatoriosService.PrefijoBotonHecho + DatosPruebaTaller.IdVehiculo(1);
        Assert.True(await Tocar(1, payload));
        Assert.True(await Tocar(1, payload));

        Assert.Equal(Hoy, await UltimoService(1));
    }

    [Theory]
    [InlineData("service_hecho:")]
    [InlineData("service_turno:")]
    public async Task El_boton_no_actua_sobre_un_vehiculo_de_otro_cliente(string prefijo)
    {
        var original = await UltimoService(2);
        // El vehículo 2 es del cliente 2; lo toca el cliente 1.
        Assert.True(await Tocar(1, prefijo + DatosPruebaTaller.IdVehiculo(2)));

        Assert.Equal(original, await UltimoService(2));
        var texto = Assert.Single(await TextosBot(1));
        Assert.Equal(BotonesTaller.TextoNoEncontrado, texto);
        Assert.DoesNotContain("ABC124", texto);
    }

    [Fact]
    public async Task El_boton_no_actua_sobre_un_vehiculo_inexistente_ni_con_payload_roto()
    {
        Assert.True(await Tocar(1, RecordatoriosService.PrefijoBotonHecho + Guid.NewGuid()));
        Assert.Equal(BotonesTaller.TextoNoEncontrado, Assert.Single(await TextosBot(1)));

        Assert.False(await Tocar(1, "service_hecho:no-es-un-guid"));
        Assert.False(await Tocar(1, "tomar:" + Guid.NewGuid()));
    }

    [Fact]
    public async Task La_plantilla_lleva_un_payload_por_boton_y_el_envio_de_un_solo_boton_sigue_igual()
    {
        var meta = new MetaEspia();
        await using var db = postgres.CrearContexto();
        var taller = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.TallerId);
        var tel = DatosPruebaTaller.TelefonoCliente(1);
        _telefonos.Add(tel);
        var wa = WhatsApp(db, meta);

        await wa.EnviarPlantilla(taller, tel, "recordatorio_service", ["Fiat Cronos (ABC123)"], payloadsBotones: ["service_turno:a", "service_hecho:a"]);
        await wa.EnviarPlantilla(taller, tel, "recordatorio_service", ["x"], payloadBoton: "tomar:b");

        var dos = JsonDocument.Parse(meta.Cuerpos[0]).RootElement.GetProperty("template").GetProperty("components")
            .EnumerateArray().Where(c => c.GetProperty("type").GetString() == "button").ToList();
        Assert.Equal(["0", "1"], dos.Select(c => c.GetProperty("index").GetString()));
        Assert.Equal(["service_turno:a", "service_hecho:a"], dos.Select(c => c.GetProperty("parameters")[0].GetProperty("payload").GetString()));

        var uno = JsonDocument.Parse(meta.Cuerpos[1]).RootElement.GetProperty("template").GetProperty("components")
            .EnumerateArray().Where(c => c.GetProperty("type").GetString() == "button").ToList();
        var boton = Assert.Single(uno);
        Assert.Equal("0", boton.GetProperty("index").GetString());
        Assert.Equal("tomar:b", boton.GetProperty("parameters")[0].GetProperty("payload").GetString());
    }
}
