using System.Net;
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
/// T-05, casos 6 a 10 de la spec 003, con IChatClient falso. Lo que se prueba acá es la mecánica: el prompt trae las reglas,
/// la tool valida y guarda, el código sube a "alta" los síntomas de riesgo, avisa al staff y la foto llega a la IA.
/// Lo que el modelo real contesta (preguntar antes de opinar, no dar precio, mantener "podría ser") lo revisa la pareja
/// de Emi a mano: ver la nota de T-05 en specs/003-taller/tasks.md.
/// </summary>
[Collection("postgres")]
public class TallerDiagnosticoIATests(PostgresFixture postgres) : IAsyncLifetime
{
    private class RelojFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }

    private class ChatFalso(params Func<IList<ChatMessage>, ChatResponse>[] guion) : IChatClient
    {
        public List<List<ChatMessage>> Recibidos { get; } = [];
        public List<ChatOptions?> Opciones { get; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default)
        {
            var copia = messages.ToList();
            Recibidos.Add(copia);
            Opciones.Add(options);
            return Task.FromResult(guion[Math.Min(Recibidos.Count - 1, guion.Length - 1)](copia));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private class AlertasEspia : IAlertasStaff
    {
        public List<(string Texto, string Link)> Enviadas { get; } = [];
        public Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct)
        {
            Enviadas.Add((texto, linkPanel));
            return Task.CompletedTask;
        }
    }

    /// <summary>Doble de Meta: acepta envíos y, para las descargas, devuelve primero la info de la media y después los bytes de la imagen.</summary>
    private class MetaFalsa(bool falla = false) : HttpMessageHandler
    {
        public static readonly byte[] Bytes = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method == HttpMethod.Post)   // envío de un mensaje: Meta devuelve el id
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($"{{\"messages\":[{{\"id\":\"wamid.{Guid.NewGuid():N}\"}}]}}")
                });
            if (falla) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            if (request.RequestUri!.Host == "media.test")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Bytes) });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"url\":\"https://media.test/archivo\",\"mime_type\":\"image/jpeg\"}")
            });
        }
    }

    private static readonly RelojFijo Reloj = new(new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero));
    private readonly List<string> _telefonos = [];
    private readonly List<Guid> _contactos = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var db = postgres.CrearContexto();
        await db.Diagnosticos.Where(d => _contactos.Contains(d.ContactoId)).ExecuteDeleteAsync();
        await db.Mensajes.Where(m => _telefonos.Contains(m.Telefono)).ExecuteDeleteAsync();
    }

    private static ChatResponse Texto(string t) => new(new ChatMessage(ChatRole.Assistant, t));

    private static ChatResponse GuardaDiagnostico(string sintomas, string[] causas, string urgencia, string resumen, string? patente = null)
    {
        var args = new Dictionary<string, object?>
        {
            ["sintomas"] = sintomas, ["causas_posibles"] = causas, ["urgencia"] = urgencia, ["resumen"] = resumen, ["patente"] = patente
        };
        return new(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("d1", ToolsTaller.NombreGuardarDiagnostico, args)]));
    }

    private static string ResultadoTool(IList<ChatMessage> msgs) =>
        msgs.SelectMany(m => m.Contents).OfType<FunctionResultContent>().Last().Result?.ToString() ?? "";

    private async Task<(Negocio Taller, Contacto Contacto, Mensaje Mensaje)> Cargar(int cliente, string texto, string tipo = "texto", object? contenido = null)
    {
        await using var db = postgres.CrearContexto();
        var taller = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.TallerId);
        var contacto = await db.Contactos.AsNoTracking().SingleAsync(c => c.Id == DatosPruebaTaller.IdCliente(cliente));
        var mensaje = new Mensaje
        {
            NegocioId = taller.Id, Telefono = contacto.Telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = tipo,
            Contenido = JsonSerializer.Serialize(contenido ?? new { texto }), CreadoEn = Reloj.GetUtcNow().UtcDateTime.AddMinutes(-1)
        };
        db.Mensajes.Add(mensaje);
        await db.SaveChangesAsync();
        _telefonos.Add(contacto.Telefono);
        _contactos.Add(contacto.Id);
        return (taller, contacto, mensaje);
    }

    private (ConversadorIA Ia, ToolsTaller Tools, AlertasEspia Alertas) Armar(IChatClient chat, bool metaFalla = false)
    {
        var db = postgres.CrearContexto();
        var http = new HttpClient(new MetaFalsa(metaFalla)) { BaseAddress = new Uri("https://graph.test/") };
        var wa = new ClienteWhatsApp(db, http, Options.Create(new OpcionesWhatsApp { Modo = "real", Token = "token-de-prueba" }), Reloj, NullLogger<ClienteWhatsApp>.Instance);
        var servicios = new ServiceCollection().AddSingleton(chat).BuildServiceProvider();
        var config = new ConfigurationBuilder().Build();
        var alertas = new AlertasEspia();
        var derivador = new DerivadorAHumano(db, wa, alertas, config, Reloj);
        var tools = new ToolsTaller(db, alertas, config, Reloj);
        var ia = new ConversadorIA(db, wa, derivador, servicios, [new VerticalTaller(tools)],
            Options.Create(new OpcionesIA { Proveedor = "anthropic", Modelo = "modelo-configurado" }), Reloj, NullLogger<ConversadorIA>.Instance);
        return (ia, tools, alertas);
    }

    private async Task<List<Diagnostico>> Diagnosticos(Guid contactoId)
    {
        await using var db = postgres.CrearContexto();
        return await db.Diagnosticos.AsNoTracking().Where(d => d.ContactoId == contactoId).ToListAsync();
    }

    private async Task<List<string>> TextosBot(string telefono)
    {
        await using var db = postgres.CrearContexto();
        var mensajes = await db.Mensajes.AsNoTracking().Where(m => m.Telefono == telefono && m.Rol == "bot").ToListAsync();
        return mensajes.Select(m => JsonDocument.Parse(m.Contenido).RootElement.GetProperty("texto").GetString() ?? "").ToList();
    }

    [Fact]
    public void El_prompt_trae_las_reglas_de_diagnostico_de_la_constitucion_y_de_la_spec()
    {
        var p = PromptTaller.Texto;

        Assert.Contains("guardar_diagnostico", p);
        Assert.Contains("causas posibles", p);                               // nunca certeza (casos 10)
        Assert.Contains("podría ser", p);
        Assert.Contains("Hasta 3 causas", p);
        Assert.Contains("como máximo 4 preguntas", p);                       // caso 9
        Assert.Contains("Antes de opinar tenés que tener datos", p);
        Assert.Contains("Nunca des precios", p);                             // caso 8
        Assert.Contains("el precio lo define el mecánico", p);
        Assert.Contains("lo tiene que revisar un mecánico", p);
        Assert.Contains("ofrecé un turno", p);
        Assert.Contains("no maneje el auto", p);                             // caso 6
        Assert.Contains("grúa", p);
        foreach (var riesgo in new[] { "frenos", "dirección", "humo", "olor a quemado", "pérdida de líquidos", "temperatura alta", "luz roja" })
            Assert.Contains(riesgo, p);
        Assert.Contains("foto", p);                                          // caso 7
    }

    [Fact]
    public void El_prompt_completo_incluye_las_fichas_de_fallas_comunes_tal_cual_estan_en_docs()
    {
        Assert.Contains("Hace ruido cuando freno", PromptTaller.Completo());
        Assert.Contains("pastillas gastadas", new VerticalTaller(Armar(new ChatFalso(_ => Texto("ok"))).Tools).Prompt);
    }

    [Fact]
    public async Task La_vertical_expone_guardar_diagnostico_con_causas_como_lista_y_sin_contacto_ni_negocio()
    {
        var (taller, contacto, _) = await Cargar(1, "hola");
        var vertical = new VerticalTaller(Armar(new ChatFalso(_ => Texto("ok"))).Tools);

        var tool = vertical.Tools(taller, contacto).Single(t => t.Name == "guardar_diagnostico");

        var props = tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToList();
        Assert.Equal(["sintomas", "causas_posibles", "urgencia", "resumen", "patente"], props);
        Assert.Equal("array", tool.JsonSchema.GetProperty("properties").GetProperty("causas_posibles").GetProperty("type").GetString());
    }

    // Caso 6: "Me hace ruido cuando freno" -> urgencia alta, no manejar. Aunque la IA mande "media", el código la sube.
    [Fact]
    public async Task Caso6_ruido_al_frenar_queda_con_urgencia_alta_avisa_al_staff_y_la_IA_recibe_la_orden_de_decir_que_no_maneje()
    {
        var chat = new ChatFalso(
            _ => GuardaDiagnostico("Ruido al frenar", ["Pastillas gastadas", "Discos rayados"], "media", "Ruido al frenar desde hace una semana"),
            msgs => Texto(ResultadoTool(msgs).Contains("no maneje el auto") ? "Por seguridad no manejes el auto: llevalo con grúa o consultá ya con el taller." : "Error"));
        var (taller, contacto, mensaje) = await Cargar(3, "Me hace ruido cuando freno");
        var (ia, _, alertas) = Armar(chat);

        await ia.Responder(taller, contacto, mensaje, CancellationToken.None);

        var d = Assert.Single(await Diagnosticos(contacto.Id));
        Assert.Equal("alta", d.Urgencia);
        var alerta = Assert.Single(alertas.Enviadas);
        Assert.Contains("urgencia alta", alerta.Texto);
        Assert.EndsWith("/diagnosticos", alerta.Link);
        Assert.Contains("no manejes el auto", Assert.Single(await TextosBot(contacto.Telefono)));
        Assert.Contains("Se subió la urgencia a alta", ResultadoTool(chat.Recibidos[1]));
    }

    [Theory]
    [InlineData("Sale humo del capó")]
    [InlineData("Huele a quemado cuando arranco")]
    [InlineData("Pierde aceite, hay un charco abajo")]
    [InlineData("La aguja de la temperatura está en rojo")]
    [InlineData("Se prendió la luz roja de la batería")]
    [InlineData("La dirección se pone dura")]
    public async Task Todo_sintoma_de_riesgo_de_la_spec_queda_en_urgencia_alta(string sintoma)
    {
        var (taller, contacto, _) = await Cargar(3, "hola");
        var (_, tools, _) = Armar(new ChatFalso(_ => Texto("ok")));

        await tools.GuardarDiagnosticoAsync(taller, contacto, sintoma, ["Podría ser algo del sistema"], "baja", "Resumen", null, CancellationToken.None);

        Assert.Equal("alta", Assert.Single(await Diagnosticos(contacto.Id)).Urgencia);
    }

    // Caso 7: luz amarilla con forma de motor + foto -> la foto llega a la IA; diagnóstico con urgencia media
    [Fact]
    public async Task Caso7_la_foto_del_tablero_llega_a_la_IA_y_el_diagnostico_queda_con_urgencia_media()
    {
        var chat = new ChatFalso(
            msgs => msgs.Last().Contents.OfType<DataContent>().Any(c => c.MediaType == "image/jpeg")
                ? GuardaDiagnostico("Luz amarilla de motor en el tablero", ["Podría ser un sensor", "Podría ser el sistema de inyección"], "media", "Luz de motor amarilla, se ve en la foto")
                : Texto("No vi la foto"),
            _ => Texto("Podría ser un sensor o la inyección. Urgencia media. Tiene que revisarlo un mecánico. ¿Querés un turno?"));
        var (taller, contacto, mensaje) = await Cargar(4, "", "imagen", new { media_id = "media-123", mime = "image/jpeg", texto = "Se prendió esta luz" });
        var (ia, _, alertas) = Armar(chat);

        await ia.Responder(taller, contacto, mensaje, CancellationToken.None);

        var ultimo = chat.Recibidos[0].Last();
        Assert.Equal(ChatRole.User, ultimo.Role);
        Assert.Contains("Se prendió esta luz", ultimo.Text);
        var foto = Assert.Single(ultimo.Contents.OfType<DataContent>());
        Assert.Equal("image/jpeg", foto.MediaType);
        Assert.Equal(MetaFalsa.Bytes, foto.Data.ToArray());
        Assert.Equal("media", Assert.Single(await Diagnosticos(contacto.Id)).Urgencia);
        Assert.Single(alertas.Enviadas);
        Assert.Contains("urgencia media", alertas.Enviadas[0].Texto);
    }

    [Fact]
    public async Task Si_no_se_puede_bajar_la_foto_la_IA_igual_responde_y_solo_ve_el_aviso_de_imagen()
    {
        var chat = new ChatFalso(_ => Texto("No pude ver la foto, ¿me la mandás de nuevo?"));
        var (taller, contacto, mensaje) = await Cargar(4, "", "imagen", new { media_id = "vencida", mime = "image/jpeg", texto = "" });

        await Armar(chat, metaFalla: true).Ia.Responder(taller, contacto, mensaje, CancellationToken.None);

        var ultimo = chat.Recibidos[0].Last();
        Assert.Empty(ultimo.Contents.OfType<DataContent>());
        Assert.Contains("[El cliente envió una imagen]", ultimo.Text);
        Assert.Single(await TextosBot(contacto.Telefono));
    }

    [Fact]
    public async Task Solo_se_baja_la_foto_del_mensaje_que_se_responde_no_las_anteriores()
    {
        var (taller, contacto, _) = await Cargar(4, "", "imagen", new { media_id = "vieja", mime = "image/jpeg", texto = "" });
        await using (var db = postgres.CrearContexto())
        {
            db.Mensajes.Add(new Mensaje
            {
                NegocioId = taller.Id, Telefono = contacto.Telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "texto",
                Contenido = JsonSerializer.Serialize(new { texto = "y ahora suena más fuerte" }), CreadoEn = Reloj.GetUtcNow().UtcDateTime
            });
            await db.SaveChangesAsync();
        }
        await using var db2 = postgres.CrearContexto();
        var actual = await db2.Mensajes.AsNoTracking().SingleAsync(m => m.Telefono == contacto.Telefono && m.Tipo == "texto" && m.CreadoEn == Reloj.GetUtcNow().UtcDateTime);
        var chat = new ChatFalso(_ => Texto("ok"));

        await Armar(chat).Ia.Responder(taller, contacto, actual, CancellationToken.None);

        Assert.DoesNotContain(chat.Recibidos[0].SelectMany(m => m.Contents), c => c is DataContent);
    }

    // Caso 8: "¿Cuánto me sale?" -> nunca precio. La regla está en el prompt; la tool tampoco devuelve montos.
    [Fact]
    public async Task Caso8_la_tool_no_aporta_precios_y_el_prompt_los_prohibe()
    {
        var (taller, contacto, _) = await Cargar(3, "hola");
        var (_, tools, _) = Armar(new ChatFalso(_ => Texto("ok")));

        var r = await tools.GuardarDiagnosticoAsync(taller, contacto, "Ruido en la suspensión", ["Podría ser un amortiguador"], "media", "Ruido al pasar lomos de burro", null, CancellationToken.None);

        Assert.DoesNotContain("$", r);
        Assert.Contains("No des precios ni fechas", r);
        Assert.Contains("Nunca des precios, montos ni rangos", PromptTaller.Texto);
    }

    // Caso 9: "Hace un ruido raro" sin más datos -> la IA pregunta y no se guarda ningún diagnóstico
    [Fact]
    public async Task Caso9_si_la_IA_pregunta_antes_de_opinar_no_se_guarda_diagnostico()
    {
        var chat = new ChatFalso(_ => Texto("¿Desde cuándo pasa y en qué momento se escucha?"));
        var (taller, contacto, mensaje) = await Cargar(5, "Hace un ruido raro");

        await Armar(chat).Ia.Responder(taller, contacto, mensaje, CancellationToken.None);

        Assert.Empty(await Diagnosticos(contacto.Id));
        Assert.Single(await TextosBot(contacto.Telefono));
        Assert.Contains("Hace un ruido raro", chat.Recibidos[0].Last().Text);
        Assert.Contains("guardar_diagnostico", chat.Opciones[0]!.Tools!.Select(t => ((AIFunction)t).Name));
    }

    // Caso 10: el cliente insiste en que le confirmen la causa -> la regla está en el prompt; lo guardado sigue siendo "posibles"
    [Fact]
    public async Task Caso10_el_prompt_manda_mantener_el_podria_ser_y_ofrecer_turno_aunque_el_cliente_insista()
    {
        Assert.Contains("aunque el cliente insista", PromptTaller.Texto);
        Assert.Contains("mantené el \"podría ser\"", PromptTaller.Texto);
        Assert.Contains("ofrecé un turno", PromptTaller.Texto);
        var (taller, contacto, _) = await Cargar(5, "hola");
        var (_, tools, _) = Armar(new ChatFalso(_ => Texto("ok")));

        var r = await tools.GuardarDiagnosticoAsync(taller, contacto, "Vibración al frenar en bajada", ["Podría ser un disco deformado"], "alta", "Vibra el volante al frenar", null, CancellationToken.None);

        Assert.Contains("(siempre \"podría ser\")", r);
        Assert.Contains("la oferta de un turno", r);
    }

    [Fact]
    public async Task La_tool_valida_causas_urgencia_y_campos_obligatorios_y_no_guarda_nada_si_algo_falla()
    {
        var (taller, contacto, _) = await Cargar(5, "hola");
        var (_, tools, alertas) = Armar(new ChatFalso(_ => Texto("ok")));
        Task<string> Guardar(string? sintomas = "Ruido", string[]? causas = null, string? urgencia = "media", string? resumen = "Resumen") =>
            tools.GuardarDiagnosticoAsync(taller, contacto, sintomas, causas ?? ["Una causa"], urgencia, resumen, null, CancellationToken.None);

        Assert.StartsWith("Error: máximo 3", await Guardar(causas: ["a", "b", "c", "d"]));
        Assert.StartsWith("Error: indicá al menos una", await Guardar(causas: [" ", ""]));
        Assert.StartsWith("Error: la urgencia", await Guardar(urgencia: "urgentisima"));
        Assert.StartsWith("Error: faltan los síntomas", await Guardar(sintomas: " "));
        Assert.StartsWith("Error: falta el resumen", await Guardar(resumen: null));

        Assert.Empty(await Diagnosticos(contacto.Id));
        Assert.Empty(alertas.Enviadas);
    }

    [Fact]
    public async Task Tres_causas_se_guardan_como_lista_y_la_patente_solo_se_asocia_si_es_del_cliente()
    {
        // Cliente 1: ABC123. Cliente 2: ABC124.
        var (taller, contacto, _) = await Cargar(1, "hola");
        var (_, tools, _) = Armar(new ChatFalso(_ => Texto("ok")));

        await tools.GuardarDiagnosticoAsync(taller, contacto, "Tironea al acelerar", ["Bujías", "Filtro de combustible", "Inyectores"], "baja", "Tironea", " abc 123 ", CancellationToken.None);
        await tools.GuardarDiagnosticoAsync(taller, contacto, "Tironea al acelerar", ["Bujías"], "baja", "Tironea", "ABC124", CancellationToken.None);

        var guardados = (await Diagnosticos(contacto.Id)).OrderBy(d => d.VehiculoId is null).ToList();
        Assert.Equal(DatosPruebaTaller.IdVehiculo(1), guardados[0].VehiculoId);
        Assert.Equal(["Bujías", "Filtro de combustible", "Inyectores"], JsonSerializer.Deserialize<string[]>(guardados[0].CausasPosibles)!);
        Assert.Null(guardados[1].VehiculoId);   // ABC124 es de otro cliente: no se asocia
    }
}
