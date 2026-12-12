using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Alertas;
using Asistente.Api.Nucleo.IA;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asistente.Tests;

/// <summary>Pruebas de la IA con un doble de IChatClient: no se llama a ningún proveedor real.</summary>
[Collection("postgres")]
public class IATests(PostgresFixture postgres)
{
    private const string Info = "{\"horarios\":\"Lunes a viernes de 8 a 23\",\"cancha\":\"Turno de 90 minutos a 20000 pesos\"}";

    /// <summary>IChatClient falso: cada llamada ejecuta el siguiente paso del guion y guarda lo que recibió.</summary>
    private class ChatFalso(params Func<IList<ChatMessage>, ChatOptions?, ChatResponse>[] guion) : IChatClient
    {
        public List<List<ChatMessage>> Recibidos { get; } = [];
        public int Llamadas => Recibidos.Count;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default)
        {
            var copia = messages.ToList();
            Recibidos.Add(copia);
            var paso = guion[Math.Min(Recibidos.Count - 1, guion.Length - 1)];
            return Task.FromResult(paso(copia, options));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private static ChatResponse Texto(string texto, int entrada = 100, int salida = 20) =>
        new(new ChatMessage(ChatRole.Assistant, texto)) { ModelId = "modelo-falso", Usage = new UsageDetails { InputTokenCount = entrada, OutputTokenCount = salida } };

    private static ChatResponse PideTool(string tool, string callId = "c1") =>
        new(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent(callId, tool, new Dictionary<string, object?> { ["dato"] = "x" })]))
        { Usage = new UsageDetails { InputTokenCount = 50, OutputTokenCount = 5 } };

    private class AlertasFalsas : IAlertasStaff
    {
        public int Llamadas;
        public Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct) { Llamadas++; return Task.CompletedTask; }
    }

    private class VerticalFalsa(params AIFunction[] tools) : IVerticalIA
    {
        public string TipoNegocio => "padel";
        public string Prompt => "PROMPT-DE-LA-VERTICAL";
        public IReadOnlyList<AIFunction> Tools(Negocio negocio, Contacto contacto) => tools;
    }

    private record Entorno(AppDbContext Db, ConversadorIA Ia, AlertasFalsas Alertas, Negocio Club, Contacto Contacto, string Telefono);

    private async Task<Entorno> Crear(ChatFalso chat, params AIFunction[] tools)
    {
        var db = postgres.CrearContexto();
        var reloj = TimeProvider.System;
        var wa = new ClienteWhatsApp(db, new HttpClient(), Options.Create(new OpcionesWhatsApp { Modo = "simulado" }), reloj, NullLogger<ClienteWhatsApp>.Instance);
        var alertas = new AlertasFalsas();
        var servicios = new ServiceCollection().AddSingleton<IChatClient>(chat).BuildServiceProvider();
        var opciones = Options.Create(new OpcionesIA { Proveedor = "anthropic", Modelo = "modelo-configurado" });
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Panel:Url"] = "https://panel.prueba" }).Build();
        var derivador = new DerivadorAHumano(db, wa, alertas, config, reloj);
        var ia = new ConversadorIA(db, wa, derivador, servicios, [new VerticalFalsa(tools)], opciones, reloj, NullLogger<ConversadorIA>.Instance);

        var club = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        club.Info = Info; // solo en memoria: no se guarda
        var telefono = "54911" + Random.Shared.NextInt64(10000000, 99999999);
        var contacto = new Contacto { NegocioId = club.Id, Telefono = telefono, CreadoEn = DateTime.UtcNow };
        db.Contactos.Add(contacto);
        await db.SaveChangesAsync();
        return new Entorno(db, ia, alertas, club, contacto, telefono);
    }

    private async Task<Mensaje> Entrante(Entorno e, string texto, DateTime? creadoEn = null, string rol = "cliente")
    {
        var m = new Mensaje
        {
            NegocioId = e.Club.Id, Telefono = e.Telefono, Rol = rol, WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "texto",
            Contenido = System.Text.Json.JsonSerializer.Serialize(new { texto }), CreadoEn = creadoEn ?? DateTime.UtcNow
        };
        e.Db.Mensajes.Add(m);
        await e.Db.SaveChangesAsync();
        return m;
    }

    private async Task<List<string>> TextosBot(string telefono)
    {
        await using var db = postgres.CrearContexto();
        var mensajes = await db.Mensajes.AsNoTracking().Where(m => m.Telefono == telefono && m.Rol == "bot").ToListAsync();
        return mensajes.Select(m => m.Contenido).ToList();
    }

    // N1 (con doble de IA)
    [Fact]
    public async Task Pregunta_sobre_la_info_se_responde_y_el_prompt_lleva_la_info_y_la_fecha()
    {
        var chat = new ChatFalso((msgs, _) =>
            Texto(msgs[0].Text.Contains("Lunes a viernes de 8 a 23") ? "Abrimos de lunes a viernes de 8 a 23." : "No sé."));
        var e = await Crear(chat);
        var m = await Entrante(e, "¿A qué hora abren?");

        await e.Ia.Responder(e.Club, e.Contacto, m, CancellationToken.None);

        Assert.Contains("Abrimos de lunes a viernes de 8 a 23.", (await TextosBot(e.Telefono)).Single());
        var sistema = chat.Recibidos[0][0];
        Assert.Equal(ChatRole.System, sistema.Role);
        Assert.Contains("No inventes", sistema.Text);                 // reglas base
        Assert.Contains("PROMPT-DE-LA-VERTICAL", sistema.Text);       // prompt de la vertical
        Assert.Contains("Fecha y hora actuales", sistema.Text);
        Assert.Equal("¿A qué hora abren?", chat.Recibidos[0][^1].Text);
    }

    // N1: tiene en cuenta lo hablado (24 h, máximo 20 mensajes)
    [Fact]
    public async Task El_historial_incluye_lo_hablado_en_24h_con_tope_de_20()
    {
        var chat = new ChatFalso((_, _) => Texto("ok"));
        var e = await Crear(chat);
        await Entrante(e, "mensaje de hace dos días", DateTime.UtcNow.AddHours(-48));
        for (var i = 1; i <= 25; i++)
            await Entrante(e, $"previo {i}", DateTime.UtcNow.AddMinutes(-60 + i), i % 2 == 0 ? "bot" : "cliente");
        var actual = await Entrante(e, "mensaje actual");

        await e.Ia.Responder(e.Club, e.Contacto, actual, CancellationToken.None);

        var historial = chat.Recibidos[0].Skip(1).ToList();
        Assert.Equal(20, historial.Count);
        Assert.Equal("mensaje actual", historial[^1].Text);
        Assert.DoesNotContain(historial, h => h.Text.Contains("dos días"));
        Assert.Equal(ChatRole.Assistant, historial.First(h => h.Text == "previo 24").Role);
    }

    // N7
    [Fact]
    public async Task Cada_llamada_a_la_IA_queda_registrada_en_uso_ia()
    {
        var chat = new ChatFalso((_, _) => PideTool("buscar"), (_, _) => Texto("listo", 300, 40));
        var tool = AIFunctionFactory.Create(([System.ComponentModel.Description("dato")] string dato) => "resultado", "buscar");
        var e = await Crear(chat, tool);
        var m = await Entrante(e, "hola");
        await using var dbCuenta = postgres.CrearContexto();
        var antes = await dbCuenta.UsoIa.CountAsync(u => u.NegocioId == e.Club.Id);

        await e.Ia.Responder(e.Club, e.Contacto, m, CancellationToken.None);

        await using var db = postgres.CrearContexto();
        var nuevos = (await db.UsoIa.Where(u => u.NegocioId == e.Club.Id).ToListAsync()).Skip(antes).ToList();
        Assert.Equal(2, nuevos.Count);
        Assert.All(nuevos, u => Assert.Equal("anthropic", u.Proveedor));
        Assert.Contains(nuevos, u => u.Modelo == "modelo-falso" && u.TokensEntrada == 300 && u.TokensSalida == 40);
        Assert.Contains(nuevos, u => u.Modelo == "modelo-configurado" && u.TokensEntrada == 50 && u.TokensSalida == 5);
    }

    [Fact]
    public async Task La_tool_se_ejecuta_y_su_resultado_vuelve_a_la_IA()
    {
        var llamadas = 0;
        var tool = AIFunctionFactory.Create(([System.ComponentModel.Description("dato")] string dato) => { llamadas++; return "CANCHA-LIBRE"; }, "buscar");
        var chat = new ChatFalso((_, _) => PideTool("buscar"),
            (msgs, _) => Texto(msgs.SelectMany(x => x.Contents).OfType<FunctionResultContent>().Any(r => r.Result?.ToString()?.Contains("CANCHA-LIBRE") == true)
                ? "Hay cancha libre." : "sin resultado"));
        var e = await Crear(chat, tool);

        await e.Ia.Responder(e.Club, e.Contacto, await Entrante(e, "¿hay cancha?"), CancellationToken.None);

        Assert.Equal(1, llamadas);
        Assert.Contains("Hay cancha libre.", (await TextosBot(e.Telefono)).Single());
    }

    [Fact]
    public async Task Pasado_el_tope_de_rondas_de_tools_deriva_y_pausa_al_contacto()
    {
        var tool = AIFunctionFactory.Create(([System.ComponentModel.Description("dato")] string dato) => "r", "buscar");
        var chat = new ChatFalso((_, _) => PideTool("buscar")); // siempre pide otra tool
        var e = await Crear(chat, tool);

        await e.Ia.Responder(e.Club, e.Contacto, await Entrante(e, "hola"), CancellationToken.None);

        Assert.Equal(ConversadorIA.MaxRondasTools + 1, chat.Llamadas);
        Assert.Equal(1, e.Alertas.Llamadas);
        await using var db = postgres.CrearContexto();
        var contacto = await db.Contactos.SingleAsync(c => c.Id == e.Contacto.Id);
        Assert.True(contacto.PausadoHasta > DateTime.UtcNow.AddHours(11));
        Assert.Contains("Le avisé a", (await TextosBot(e.Telefono)).Single());
    }

    [Fact]
    public async Task Si_la_IA_llama_a_derivar_a_humano_se_deriva_y_no_se_vuelve_a_llamar_ni_a_responder()
    {
        var chat = new ChatFalso((_, _) => new(new ChatMessage(ChatRole.Assistant,
            [new FunctionCallContent("c1", "derivar_a_humano", new Dictionary<string, object?> { ["resumen"] = "Pide hablar con alguien" })])),
            (_, _) => Texto("esto no debería enviarse"));
        var e = await Crear(chat);

        await e.Ia.Responder(e.Club, e.Contacto, await Entrante(e, "quiero hablar con una persona"), CancellationToken.None);

        Assert.Equal(1, chat.Llamadas);
        Assert.Equal(1, e.Alertas.Llamadas);
        await using var db = postgres.CrearContexto();
        var contacto = await db.Contactos.SingleAsync(c => c.Id == e.Contacto.Id);
        Assert.True(contacto.PausadoHasta > DateTime.UtcNow.AddHours(11));
        var enviados = await TextosBot(e.Telefono);
        Assert.Contains("Le avisé a", enviados.Single());
        Assert.DoesNotContain("no debería", enviados.Single());
    }

    [Fact]
    public async Task Ante_un_error_del_proveedor_reintenta_una_vez()
    {
        var chat = new ChatFalso((_, _) => throw new HttpRequestException("falla"), (_, _) => Texto("ahora sí"));
        var e = await Crear(chat);

        await e.Ia.Responder(e.Club, e.Contacto, await Entrante(e, "hola"), CancellationToken.None);

        Assert.Equal(2, chat.Llamadas);
        Assert.Contains("ahora sí", (await TextosBot(e.Telefono)).Single());
    }

    [Fact]
    public async Task Si_el_reintento_tambien_falla_el_error_sube_y_no_se_responde()
    {
        var chat = new ChatFalso((_, _) => throw new HttpRequestException("falla"));
        var e = await Crear(chat);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            e.Ia.Responder(e.Club, e.Contacto, Entrante(e, "hola").GetAwaiter().GetResult(), CancellationToken.None));

        Assert.Equal(2, chat.Llamadas);
        Assert.Empty(await TextosBot(e.Telefono));
    }

    // N6
    [Fact]
    public void El_proveedor_y_el_modelo_se_eligen_por_configuracion()
    {
        using var cliente = FabricaChatClient.Crear(new OpcionesIA { Proveedor = "anthropic", Modelo = "modelo-uno", ApiKey = "clave-inventada-de-prueba" });
        var meta = cliente.GetService<ChatClientMetadata>();
        Assert.Equal("modelo-uno", meta?.DefaultModelId);

        using var otro = FabricaChatClient.Crear(new OpcionesIA { Proveedor = "Anthropic", Modelo = "modelo-dos", ApiKey = "clave-inventada-de-prueba" });
        Assert.Equal("modelo-dos", otro.GetService<ChatClientMetadata>()?.DefaultModelId);
    }

    [Fact]
    public void Un_proveedor_sin_adaptador_da_un_error_claro()
    {
        var ex = Assert.Throws<IAConfiguracionException>(() =>
            FabricaChatClient.Crear(new OpcionesIA { Proveedor = "inexistente", Modelo = "m", ApiKey = "clave-inventada-de-prueba" }));
        Assert.Contains("inexistente", ex.Message);
        Assert.DoesNotContain("clave-inventada", ex.Message);
    }

    [Fact]
    public void Sin_api_key_falla_con_error_claro_sin_filtrar_datos()
    {
        var ex = Assert.Throws<IAConfiguracionException>(() => FabricaChatClient.Crear(new OpcionesIA { Proveedor = "anthropic", Modelo = "m" }));
        Assert.Contains("IA:ApiKey", ex.Message);
    }

    [Fact]
    public async Task La_app_arranca_sin_api_key_y_falla_solo_al_pedir_el_cliente_de_IA()
    {
        await using var fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Db", postgres.ConnectionString);
            b.UseSetting("IA:ApiKey", "");
            b.ConfigureServices(s => s.Remove(s.Single(d => d.ImplementationType == typeof(ProcesadorMensajes))));
        });

        var respuesta = await fabrica.CreateClient().GetAsync("/salud");
        Assert.True(respuesta.IsSuccessStatusCode);
        Assert.Throws<IAConfiguracionException>(() => fabrica.Services.GetRequiredService<IChatClient>());
    }
}
