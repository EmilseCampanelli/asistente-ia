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
/// Casos 1 y 2 de la spec 002 en modo simulado: IChatClient falso, sin proveedor real. Verifican que a la IA le llega
/// la vertical de pádel con la info real del club y que el flujo de respuesta y derivación funciona. Que el modelo
/// real responda bien (precio correcto, no inventar) se revisa a mano cuando haya API key.
/// </summary>
[Collection("postgres")]
public class PadelConsultasTests(PostgresFixture postgres)
{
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

    private class AlertasFalsas : IAlertasStaff
    {
        public int Llamadas;
        public Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct) { Llamadas++; return Task.CompletedTask; }
    }

    private static ChatResponse Texto(string t) => new(new ChatMessage(ChatRole.Assistant, t));

    private static string Sistema(IList<ChatMessage> msgs) => msgs[0].Text;

    private async Task<(ConversadorIA Ia, AlertasFalsas Alertas, Negocio Club, Contacto Contacto, Mensaje Mensaje)> Crear(IChatClient chat, string pregunta)
    {
        var db = postgres.CrearContexto();
        var reloj = TimeProvider.System;
        var wa = new ClienteWhatsApp(db, new HttpClient(), Options.Create(new OpcionesWhatsApp { Modo = "simulado" }), reloj, NullLogger<ClienteWhatsApp>.Instance);
        var alertas = new AlertasFalsas();
        var servicios = new ServiceCollection().AddSingleton(chat).BuildServiceProvider();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Panel:Url"] = "https://panel.prueba" }).Build();
        var derivador = new DerivadorAHumano(db, wa, alertas, config, reloj);
        var ia = new ConversadorIA(db, wa, derivador, servicios, [new VerticalPadel(new ToolsPadel(db, alertas, config, reloj))],
            Options.Create(new OpcionesIA { Proveedor = "anthropic", Modelo = "modelo-configurado" }), reloj, NullLogger<ConversadorIA>.Instance);

        var club = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId); // con la info de prueba de P-01
        var telefono = "54911" + Random.Shared.NextInt64(10000000, 99999999);
        var contacto = new Contacto { NegocioId = club.Id, Telefono = telefono, CreadoEn = DateTime.UtcNow };
        db.Contactos.Add(contacto);
        var mensaje = new Mensaje
        {
            NegocioId = club.Id, Telefono = telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "texto",
            Contenido = System.Text.Json.JsonSerializer.Serialize(new { texto = pregunta }), CreadoEn = DateTime.UtcNow
        };
        db.Mensajes.Add(mensaje);
        await db.SaveChangesAsync();
        return (ia, alertas, club, contacto, mensaje);
    }

    private async Task<List<string>> TextosBot(string telefono)
    {
        await using var db = postgres.CrearContexto();
        var mensajes = await db.Mensajes.AsNoTracking().Where(m => m.Telefono == telefono && m.Rol == "bot").ToListAsync();
        return mensajes.Select(m => m.Contenido).ToList();
    }

    [Fact]
    public void La_vertical_de_padel_es_la_de_tipo_padel_y_sus_reglas_cubren_consultas()
    {
        var vertical = new VerticalPadel(null!);
        Assert.Equal("padel", vertical.TipoNegocio);
        Assert.Contains("solo con la información del club", vertical.Prompt);
        Assert.Contains("3 o 4 líneas", vertical.Prompt);
        Assert.Contains("no lo inventes", vertical.Prompt);
        Assert.Contains("derivar_a_humano", vertical.Prompt);
        Assert.Contains("Nunca digas que un turno está reservado", vertical.Prompt);
    }

    // Caso 1: precio del sábado a la noche según la info cargada
    [Fact]
    public async Task Caso1_consulta_de_precio_la_IA_recibe_el_prompt_de_padel_y_la_info_del_club_y_se_responde_por_WhatsApp()
    {
        var chat = new ChatFalso(msgs => Texto(Sistema(msgs).Contains("40000") && Sistema(msgs).Contains("pico")
            ? "El turno en horario pico sale $40.000." : "No sé."));
        var e = await Crear(chat, "¿Cuánto sale el turno el sábado a la noche?");

        await e.Ia.Responder(e.Club, e.Contacto, e.Mensaje, CancellationToken.None);

        var sistema = Sistema(chat.Recibidos[0]);
        Assert.Contains(PromptPadel.Texto, sistema);                 // prompt de pádel
        Assert.Contains("No inventes", sistema);                     // reglas base del núcleo
        Assert.Contains("Av. Siempreviva 742", sistema);             // info del club
        Assert.Contains("28000", sistema);
        Assert.Equal("¿Cuánto sale el turno el sábado a la noche?", chat.Recibidos[0][^1].Text);
        var respuesta = Assert.Single(await TextosBot(e.Contacto.Telefono));
        Assert.Contains("$40.000", respuesta);
        Assert.True(respuesta.Split('\n').Length <= 4);
    }

    // Caso 2: dato no cargado; la IA no inventa y, si el jugador acepta, se deriva
    [Fact]
    public async Task Caso2_dato_no_cargado_la_info_no_lo_tiene_y_al_aceptar_se_deriva_a_una_persona()
    {
        var chat = new ChatFalso(
            msgs => Texto(Sistema(msgs).Contains("estacionamiento", StringComparison.OrdinalIgnoreCase)
                ? "Sí, hay estacionamiento." : "Eso no lo tengo cargado. ¿Querés que te contacte una persona del club?"),
            msgs => new ChatResponse(new ChatMessage(ChatRole.Assistant,
                [new FunctionCallContent("c1", "derivar_a_humano", new Dictionary<string, object?> { ["resumen"] = "Consulta por estacionamiento" })])));
        var e = await Crear(chat, "¿Tienen estacionamiento?");

        // La info de prueba no menciona estacionamiento: la IA no tiene de dónde inventarlo.
        await e.Ia.Responder(e.Club, e.Contacto, e.Mensaje, CancellationToken.None);
        Assert.DoesNotContain("estacionamiento", e.Club.Info, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("estacionamiento", Sistema(chat.Recibidos[0]),StringComparison.OrdinalIgnoreCase);
        Assert.Contains("contacte una persona", (await TextosBot(e.Contacto.Telefono)).Single());

        // El jugador acepta: la IA tiene a mano derivar_a_humano (tool común) y el ciclo deriva y pausa.
        var aceptar = new Mensaje
        {
            NegocioId = e.Club.Id, Telefono = e.Contacto.Telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "texto",
            Contenido = System.Text.Json.JsonSerializer.Serialize(new { texto = "Sí, por favor" }), CreadoEn = DateTime.UtcNow.AddSeconds(1)
        };
        await using (var db = postgres.CrearContexto()) { db.Mensajes.Add(aceptar); await db.SaveChangesAsync(); }
        await e.Ia.Responder(e.Club, e.Contacto, aceptar, CancellationToken.None);

        Assert.Equal(1, e.Alertas.Llamadas);
        Assert.Contains(await TextosBot(e.Contacto.Telefono), t => t.Contains("Le avisé a"));
    }
}
