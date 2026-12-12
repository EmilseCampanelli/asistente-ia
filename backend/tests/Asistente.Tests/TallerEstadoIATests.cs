using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Alertas;
using Asistente.Api.Nucleo.IA;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Asistente.Api.Taller;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asistente.Tests;

/// <summary>
/// T-04, caso 5 de la spec 003 ("¿Está mi auto?") en modo simulado y con IChatClient falso. Se prueba que la tool devuelve
/// el estado correcto y solo de los vehículos de quien escribe. Que el modelo real elija usarla y redacte bien se revisa a
/// mano cuando haya API key.
/// </summary>
[Collection("postgres")]
public class TallerEstadoIATests(PostgresFixture postgres) : IAsyncLifetime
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

    private static readonly RelojFijo Reloj = new(new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero));
    private readonly List<string> _telefonos = [];

    // Cliente 1: ABC123 (Fiat Cronos) y ABC133 (Renault Kangoo). Cliente 2: ABC124 (Ford Fiesta).
    private static readonly Guid Vehiculo1 = DatosPruebaTaller.IdVehiculo(1);
    private static readonly Guid Vehiculo11 = DatosPruebaTaller.IdVehiculo(11);
    private static readonly Guid Vehiculo2 = DatosPruebaTaller.IdVehiculo(2);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var db = postgres.CrearContexto();
        await db.Ordenes.Where(o => o.VehiculoId == Vehiculo1 || o.VehiculoId == Vehiculo11 || o.VehiculoId == Vehiculo2).ExecuteDeleteAsync();
        await db.Mensajes.Where(m => _telefonos.Contains(m.Telefono)).ExecuteDeleteAsync();
    }

    private static ChatResponse Texto(string t) => new(new ChatMessage(ChatRole.Assistant, t));

    private static ChatResponse LlamaTool(IDictionary<string, object?>? args = null) =>
        new(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("c1", ToolsTaller.NombreConsultarEstado, args)]));

    private static string ResultadoTool(IList<ChatMessage> msgs) =>
        msgs.SelectMany(m => m.Contents).OfType<FunctionResultContent>().Last().Result?.ToString() ?? "";

    private async Task PonerOrden(Guid vehiculo, string estado, bool abierta = true)
    {
        await using var db = postgres.CrearContexto();
        db.Ordenes.Add(new Orden
        {
            Id = Guid.NewGuid(), NegocioId = AppDbContext.TallerId, VehiculoId = vehiculo, Estado = estado, Abierta = abierta,
            CreadoEn = Reloj.GetUtcNow().UtcDateTime, ActualizadoEn = Reloj.GetUtcNow().UtcDateTime
        });
        await db.SaveChangesAsync();
    }

    private async Task<(Negocio Taller, Contacto Contacto, Mensaje Mensaje)> Cargar(int cliente, string texto)
    {
        await using var db = postgres.CrearContexto();
        var taller = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.TallerId);
        var contacto = await db.Contactos.AsNoTracking().SingleAsync(c => c.Id == DatosPruebaTaller.IdCliente(cliente));
        var mensaje = new Mensaje
        {
            NegocioId = taller.Id, Telefono = contacto.Telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "texto",
            Contenido = JsonSerializer.Serialize(new { texto }), CreadoEn = Reloj.GetUtcNow().UtcDateTime.AddMinutes(-1)
        };
        db.Mensajes.Add(mensaje);
        await db.SaveChangesAsync();
        _telefonos.Add(contacto.Telefono);
        return (taller, contacto, mensaje);
    }

    private (ConversadorIA Ia, ToolsTaller Tools) Armar(IChatClient chat)
    {
        var db = postgres.CrearContexto();
        var wa = new ClienteWhatsApp(db, new HttpClient(), Options.Create(new OpcionesWhatsApp { Modo = "simulado" }), Reloj, NullLogger<ClienteWhatsApp>.Instance);
        var servicios = new ServiceCollection().AddSingleton(chat).BuildServiceProvider();
        var config = new ConfigurationBuilder().Build();
        var derivador = new DerivadorAHumano(db, wa, new AlertasNulas(), config, Reloj);
        var tools = new ToolsTaller(db, new AlertasNulas(), config, Reloj);
        var ia = new ConversadorIA(db, wa, derivador, servicios, [new VerticalTaller(tools)],
            Options.Create(new OpcionesIA { Proveedor = "anthropic", Modelo = "modelo-configurado" }), Reloj, NullLogger<ConversadorIA>.Instance);
        return (ia, tools);
    }

    private class AlertasNulas : IAlertasStaff
    {
        public Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct) => Task.CompletedTask;
    }

    private async Task<List<string>> TextosBot(string telefono)
    {
        await using var db = postgres.CrearContexto();
        var mensajes = await db.Mensajes.AsNoTracking().Where(m => m.Telefono == telefono && m.Rol == "bot").ToListAsync();
        return mensajes.Select(m => m.Contenido).ToList();
    }

    [Fact]
    public void El_prompt_de_taller_explica_la_tool_y_prohibe_fechas_y_precios()
    {
        Assert.Contains("consultar_estado_vehiculo", PromptTaller.Texto);
        Assert.Contains("Nunca des fechas de entrega ni precios", PromptTaller.Texto);
    }

    [Fact]
    public async Task La_vertical_expone_la_tool_sin_parametros_para_que_la_IA_no_pueda_pedir_otro_cliente()
    {
        var (taller, contacto, _) = await Cargar(1, "hola");
        var vertical = new VerticalTaller(Armar(new ChatFalso(_ => Texto("ok"))).Tools);

        Assert.Equal("taller", vertical.TipoNegocio);
        var tool = vertical.Tools(taller, contacto).Single(t => t.Name == "consultar_estado_vehiculo");
        var propiedades = tool.JsonSchema.GetProperty("properties");
        Assert.Empty(propiedades.EnumerateObject());
    }

    // Caso 5: "¿Está mi auto?" -> la IA usa la tool y responde el estado actual de la orden
    [Fact]
    public async Task Caso5_cliente_pregunta_por_su_auto_y_el_bot_responde_el_estado_de_su_orden()
    {
        await PonerOrden(Vehiculo2, "listo");
        var chat = new ChatFalso(
            _ => LlamaTool(),
            msgs => Texto(ResultadoTool(msgs).Contains("Ford Fiesta (ABC124): está listo para retirar") ? "Tu Fiesta está listo para retirar." : "Error"));
        var (taller, contacto, mensaje) = await Cargar(2, "¿Está mi auto?");

        await Armar(chat).Ia.Responder(taller, contacto, mensaje, CancellationToken.None);

        Assert.Equal("Tu Fiesta está listo para retirar.", JsonDocument.Parse(Assert.Single(await TextosBot(contacto.Telefono))).RootElement.GetProperty("texto").GetString());
    }

    [Fact]
    public async Task El_estado_sale_de_la_orden_abierta_y_sin_orden_abierta_lo_dice()
    {
        await PonerOrden(Vehiculo1, "esperando_repuesto");
        await PonerOrden(Vehiculo11, "entregado", abierta: false);   // orden cerrada: no cuenta
        var (_, contacto, _) = await Cargar(1, "hola");
        var tools = Armar(new ChatFalso(_ => Texto("ok"))).Tools;

        var r = await tools.ConsultarEstado(AppDbContext.TallerId, contacto.Id, CancellationToken.None);

        Assert.Contains("Fiat Cronos (ABC123): está esperando un repuesto", r);
        Assert.Contains("Renault Kangoo (ABC133): no tiene una orden abierta en el taller", r);
    }

    [Fact]
    public async Task Nunca_devuelve_vehiculos_de_otro_cliente_aunque_la_IA_mande_una_patente()
    {
        await PonerOrden(Vehiculo1, "en_reparacion");   // del cliente 1
        await PonerOrden(Vehiculo2, "listo");           // del cliente 2
        var chat = new ChatFalso(
            _ => LlamaTool(new Dictionary<string, object?> { ["patente"] = "ABC123", ["contacto_id"] = DatosPruebaTaller.IdCliente(1) }),
            msgs => Texto(ResultadoTool(msgs)));
        var (taller, contacto, mensaje) = await Cargar(2, "¿Cómo va el auto de ABC123?");

        await Armar(chat).Ia.Responder(taller, contacto, mensaje, CancellationToken.None);

        var respuesta = Assert.Single(await TextosBot(contacto.Telefono));
        Assert.Contains("ABC124", respuesta);
        Assert.DoesNotContain("ABC123", respuesta);
        Assert.DoesNotContain("ABC133", respuesta);
        Assert.DoesNotContain("Cronos", respuesta);
    }

    [Fact]
    public async Task Un_contacto_sin_vehiculos_recibe_instruccion_de_no_inventar_y_no_ve_los_de_otros()
    {
        await using var db = postgres.CrearContexto();
        var telefono = "54911" + Random.Shared.NextInt64(10000000, 99999999);
        var nuevo = new Contacto { NegocioId = AppDbContext.TallerId, Telefono = telefono, CreadoEn = DateTime.UtcNow };
        db.Contactos.Add(nuevo);
        await db.SaveChangesAsync();
        try
        {
            var r = await new ToolsTaller(db, new AlertasNulas(), new ConfigurationBuilder().Build(), Reloj).ConsultarEstado(AppDbContext.TallerId, nuevo.Id, CancellationToken.None);

            Assert.Contains("No hay vehículos cargados", r);
            Assert.DoesNotContain("ABC1", r);
        }
        finally { await db.Contactos.Where(c => c.Id == nuevo.Id).ExecuteDeleteAsync(); }
    }

    [Fact]
    public async Task Un_cliente_de_otro_negocio_no_ve_vehiculos_del_taller()
    {
        var r = await Armar(new ChatFalso(_ => Texto("ok"))).Tools.ConsultarEstado(AppDbContext.ClubId, DatosPruebaTaller.IdCliente(1), CancellationToken.None);

        Assert.Contains("No hay vehículos cargados", r);
        Assert.DoesNotContain("ABC123", r);
    }
}
