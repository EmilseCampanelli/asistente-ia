using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Alertas;
using Asistente.Api.Nucleo.IA;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Asistente.Api.Padel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asistente.Tests;

/// <summary>
/// P4 de la spec 002 (sumarse a los avisos) en modo simulado, con IChatClient falso. Que el modelo real ofrezca los
/// avisos una sola vez y al final de la conversación se revisa a mano cuando haya API key.
/// </summary>
[Collection("postgres")]
public class PadelAvisosTests(PostgresFixture postgres)
{
    private class RelojFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }

    private class ChatFalso(params Func<IList<ChatMessage>, ChatResponse>[] guion) : IChatClient
    {
        public int Llamadas { get; private set; }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default)
        {
            Llamadas++;
            return Task.FromResult(guion[Math.Min(Llamadas - 1, guion.Length - 1)](messages.ToList()));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private class AlertasFalsas : IAlertasStaff
    {
        public Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct) => Task.CompletedTask;
    }

    private static readonly RelojFijo Reloj = new(new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero));

    private static ChatResponse Texto(string t) => new(new ChatMessage(ChatRole.Assistant, t));

    private static ChatResponse LlamaTool(bool acepta, params FranjaAviso[] franjas) =>
        new(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("c1", ToolsPadel.NombreGuardarAvisos,
            new Dictionary<string, object?>
            {
                ["acepta"] = acepta,
                ["franjas"] = JsonSerializer.SerializeToElement(franjas)
            })]));

    private static string ResultadoTool(IList<ChatMessage> msgs) =>
        msgs.SelectMany(m => m.Contents).OfType<FunctionResultContent>().Last().Result?.ToString() ?? "";

    private record Entorno(ConversadorIA Ia, ToolsPadel Tools, Negocio Club, Contacto Contacto, Mensaje Mensaje);

    private async Task<Entorno> Crear(IChatClient chat, string texto, Action<Contacto>? ajustar = null)
    {
        var db = postgres.CrearContexto();
        var wa = new ClienteWhatsApp(db, new HttpClient(), Options.Create(new OpcionesWhatsApp { Modo = "simulado" }), Reloj, NullLogger<ClienteWhatsApp>.Instance);
        var alertas = new AlertasFalsas();
        var servicios = new ServiceCollection().AddSingleton(chat).BuildServiceProvider();
        var config = new ConfigurationBuilder().Build();
        var derivador = new DerivadorAHumano(db, wa, alertas, config, Reloj);
        var tools = new ToolsPadel(db, alertas, config, Reloj);
        var ia = new ConversadorIA(db, wa, derivador, servicios, [new VerticalPadel(tools)],
            Options.Create(new OpcionesIA { Proveedor = "anthropic", Modelo = "modelo-configurado" }), Reloj, NullLogger<ConversadorIA>.Instance);

        var club = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        var telefono = "54911" + Random.Shared.NextInt64(10000000, 99999999);
        var contacto = new Contacto { NegocioId = club.Id, Telefono = telefono, CreadoEn = DateTime.UtcNow };
        ajustar?.Invoke(contacto);
        db.Contactos.Add(contacto);
        var mensaje = new Mensaje
        {
            NegocioId = club.Id, Telefono = telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "texto",
            Contenido = JsonSerializer.Serialize(new { texto }), CreadoEn = Reloj.GetUtcNow().UtcDateTime.AddMinutes(-1)
        };
        db.Mensajes.Add(mensaje);
        await db.SaveChangesAsync();
        return new Entorno(ia, tools, club, contacto, mensaje);
    }

    private async Task<Contacto> Recargar(Guid id)
    {
        await using var db = postgres.CrearContexto();
        return await db.Contactos.AsNoTracking().SingleAsync(c => c.Id == id);
    }

    private async Task<List<Preferencia>> PreferenciasDe(Guid id)
    {
        await using var db = postgres.CrearContexto();
        return await db.Preferencias.AsNoTracking().Where(p => p.ContactoId == id).OrderBy(p => p.DiaSemana).ToListAsync();
    }

    private static readonly FranjaAviso[] Jueves = [new("jueves", "19:00", "22:00"), new("sábado", "10:00", "13:00")];

    [Fact]
    public void El_prompt_ofrece_los_avisos_una_sola_vez_y_solo_con_la_tool_disponible()
    {
        var p = PromptPadel.Texto;
        Assert.Contains("guardar_preferencias_avisos", p);
        Assert.Contains("UNA sola vez", p);
        Assert.Contains("Si no la tenés, no hables de avisos", p);
        Assert.Contains("no insistas", p);
    }

    [Fact]
    public async Task Jugador_que_acepta_queda_con_consentimiento_con_fecha_y_con_sus_preferencias()
    {
        var chat = new ChatFalso(
            _ => LlamaTool(true, Jueves),
            msgs => Texto(ResultadoTool(msgs).StartsWith("Listo") ? "Dale, te aviso. Escribí BAJA cuando quieras." : "Error"));
        var e = await Crear(chat, "Sí, quiero. Juego jueves de 19 a 22 y sábados de 10 a 13");

        await e.Ia.Responder(e.Club, e.Contacto, e.Mensaje, CancellationToken.None);

        var c = await Recargar(e.Contacto.Id);
        Assert.True(c.AceptaAvisos);
        Assert.Equal(Reloj.GetUtcNow().UtcDateTime, c.AceptaAvisosEn);
        Assert.Null(c.BajaEn);

        var prefs = await PreferenciasDe(c.Id);
        Assert.Equal(2, prefs.Count);
        Assert.Equal((short)4, prefs[0].DiaSemana);
        Assert.Equal(new TimeOnly(19, 0), prefs[0].HoraDesde);
        Assert.Equal(new TimeOnly(22, 0), prefs[0].HoraHasta);
        Assert.Equal((short)6, prefs[1].DiaSemana);
    }

    [Fact]
    public async Task Despues_de_aceptar_la_tool_ya_no_se_expone_y_se_le_deja_de_ofrecer()
    {
        var e = await Crear(new ChatFalso(_ => Texto("ok")), "hola");
        var vertical = new VerticalPadel(e.Tools);

        Assert.Contains(vertical.Tools(e.Club, e.Contacto), t => t.Name == ToolsPadel.NombreGuardarAvisos);

        await e.Tools.GuardarAvisos(e.Contacto.Id, true, Jueves, CancellationToken.None);

        Assert.DoesNotContain(vertical.Tools(e.Club, e.Contacto), t => t.Name == ToolsPadel.NombreGuardarAvisos);
        Assert.Contains(vertical.Tools(e.Club, e.Contacto), t => t.Name == ToolsPadel.NombreCrearSolicitud);
    }

    [Fact]
    public async Task Jugador_dado_de_baja_no_recibe_la_tool_ni_se_le_guarda_el_consentimiento()
    {
        var e = await Crear(new ChatFalso(_ => Texto("ok")), "hola", c => c.BajaEn = Reloj.GetUtcNow().UtcDateTime.AddDays(-3));

        Assert.DoesNotContain(new VerticalPadel(e.Tools).Tools(e.Club, e.Contacto), t => t.Name == ToolsPadel.NombreGuardarAvisos);

        var resultado = await e.Tools.GuardarAvisos(e.Contacto.Id, true, Jueves, CancellationToken.None);

        Assert.StartsWith("No se guardó", resultado);
        Assert.False((await Recargar(e.Contacto.Id)).AceptaAvisos);
        Assert.Empty(await PreferenciasDe(e.Contacto.Id));
    }

    [Fact]
    public async Task Si_no_acepta_no_se_guarda_nada()
    {
        var e = await Crear(new ChatFalso(_ => Texto("ok")), "hola");

        var resultado = await e.Tools.GuardarAvisos(e.Contacto.Id, false, Jueves, CancellationToken.None);

        Assert.StartsWith("No se guardó", resultado);
        var c = await Recargar(e.Contacto.Id);
        Assert.False(c.AceptaAvisos);
        Assert.Null(c.AceptaAvisosEn);
        Assert.Empty(await PreferenciasDe(c.Id));
    }

    [Theory]
    [InlineData("domingo2", "19:00", "22:00")]   // día inválido
    [InlineData("jueves", "7pm", "22:00")]       // hora inválida
    [InlineData("jueves", "22:00", "19:00")]     // rango invertido
    public async Task Franjas_invalidas_devuelven_error_y_no_guardan_nada(string dia, string desde, string hasta)
    {
        var e = await Crear(new ChatFalso(_ => Texto("ok")), "hola");

        var resultado = await e.Tools.GuardarAvisos(e.Contacto.Id, true, [new FranjaAviso(dia, desde, hasta)], CancellationToken.None);

        Assert.StartsWith("Error", resultado);
        Assert.False((await Recargar(e.Contacto.Id)).AceptaAvisos);
        Assert.Empty(await PreferenciasDe(e.Contacto.Id));
    }

    [Fact]
    public async Task Aceptar_sin_franjas_pide_los_horarios_y_no_guarda_nada()
    {
        var e = await Crear(new ChatFalso(_ => Texto("ok")), "hola");

        var resultado = await e.Tools.GuardarAvisos(e.Contacto.Id, true, [], CancellationToken.None);

        Assert.StartsWith("Error", resultado);
        Assert.False((await Recargar(e.Contacto.Id)).AceptaAvisos);
    }

    [Fact]
    public async Task Guardar_de_nuevo_reemplaza_las_preferencias_anteriores()
    {
        var e = await Crear(new ChatFalso(_ => Texto("ok")), "hola");
        await e.Tools.GuardarAvisos(e.Contacto.Id, true, Jueves, CancellationToken.None);

        await e.Tools.GuardarAvisos(e.Contacto.Id, true, [new("Lunes", "08:00", "10:00")], CancellationToken.None);

        var prefs = await PreferenciasDe(e.Contacto.Id);
        var unica = Assert.Single(prefs);
        Assert.Equal((short)1, unica.DiaSemana);
    }
}
