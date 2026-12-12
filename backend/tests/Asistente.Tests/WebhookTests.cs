using System.Diagnostics;
using System.Net;
using System.Text;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asistente.Tests;

[Collection("postgres")]
public class WebhookTests(PostgresFixture postgres) : IDisposable
{
    private const string Secreto = "secreto-de-prueba-inventado";
    private const string VerifyToken = "verify-de-prueba";
    private const string PhoneNumberIdClub = "100000000000001";

    private readonly WebApplicationFactory<Program> _fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("ConnectionStrings:Db", postgres.ConnectionString);
        b.UseSetting("WhatsApp:Modo", "simulado");
        b.UseSetting("WhatsApp:AppSecret", Secreto);
        b.UseSetting("WhatsApp:VerifyToken", VerifyToken);
        // Estas pruebas miran la cola y los mensajes sin procesar: el worker no tiene que consumirlos.
        b.ConfigureServices(s => s.Remove(s.Single(d => d.ImplementationType == typeof(ProcesadorMensajes))));
    });

    public void Dispose() => _fabrica.Dispose();

    private static string PedidoTexto(string waId, string phoneNumberId = PhoneNumberIdClub, string texto = "Hola, ¿tienen cancha?") => """
        {"object":"whatsapp_business_account","entry":[{"id":"1","changes":[{"field":"messages","value":{
          "messaging_product":"whatsapp",
          "metadata":{"display_phone_number":"5491100000000","phone_number_id":"@PNID"},
          "contacts":[{"profile":{"name":"Cliente Prueba"},"wa_id":"5491100008001"}],
          "messages":[{"from":"5491100008001","id":"@WAID","timestamp":"1700000000","type":"text","text":{"body":"@TEXTO"}}]}}]}]}
        """.Replace("@PNID", phoneNumberId).Replace("@WAID", waId).Replace("@TEXTO", texto);

    private static HttpRequestMessage Post(string json, string? secreto = Secreto)
    {
        var cuerpo = Encoding.UTF8.GetBytes(json);
        var pedido = new HttpRequestMessage(HttpMethod.Post, "/webhooks/whatsapp")
        {
            Content = new ByteArrayContent(cuerpo)
        };
        pedido.Content.Headers.ContentType = new("application/json");
        if (secreto is not null)
            pedido.Headers.Add("X-Hub-Signature-256", FirmaWhatsApp.Encabezado(cuerpo, secreto));
        return pedido;
    }

    private async Task<int> Contar(string waId)
    {
        await using var db = postgres.CrearContexto();
        return await db.Mensajes.CountAsync(m => m.WaMessageId == waId);
    }

    [Fact]
    public async Task Get_con_token_correcto_devuelve_el_challenge()
    {
        var http = _fabrica.CreateClient();

        var r = await http.GetAsync($"/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token={VerifyToken}&hub.challenge=12345");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("12345", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Get_con_token_incorrecto_responde_403()
    {
        var http = _fabrica.CreateClient();

        var r = await http.GetAsync("/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token=otro&hub.challenge=12345");

        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task Post_con_firma_invalida_responde_401_y_no_guarda()
    {
        var http = _fabrica.CreateClient();
        var waId = $"wamid.{Guid.NewGuid():N}";

        var r = await http.SendAsync(Post(PedidoTexto(waId), "otro-secreto"));
        var sinFirma = await http.SendAsync(Post(PedidoTexto(waId), null));

        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, sinFirma.StatusCode);
        Assert.Equal(0, await Contar(waId));
    }

    [Fact]
    public async Task Mismo_pedido_dos_veces_guarda_un_solo_mensaje_encola_una_vez_y_responde_rapido()
    {
        var http = _fabrica.CreateClient();
        var cola = _fabrica.Services.GetRequiredService<ColaMensajes>();
        var waId = $"wamid.{Guid.NewGuid():N}";
        var json = PedidoTexto(waId);

        var reloj = Stopwatch.StartNew();
        var r1 = await http.SendAsync(Post(json));
        var r2 = await http.SendAsync(Post(json));
        reloj.Stop();

        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
        Assert.Equal(1, await Contar(waId));
        Assert.True(reloj.Elapsed < TimeSpan.FromSeconds(2), $"Tardó {reloj.Elapsed}");

        await using var db = postgres.CrearContexto();
        var guardado = await db.Mensajes.SingleAsync(m => m.WaMessageId == waId);
        Assert.Equal("cliente", guardado.Rol);
        Assert.Equal("texto", guardado.Tipo);
        Assert.Null(guardado.ProcesadoEn);
        Assert.Equal(AppDbContext.ClubId, guardado.NegocioId);

        var encolados = new List<Guid>();
        while (cola.Lector.TryRead(out var id)) encolados.Add(id);
        Assert.Single(encolados, guardado.Id);
    }

    [Fact]
    public async Task Negocio_desconocido_responde_200_sin_guardar()
    {
        var http = _fabrica.CreateClient();
        var waId = $"wamid.{Guid.NewGuid():N}";

        var r = await http.SendAsync(Post(PedidoTexto(waId, phoneNumberId: "999999")));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(0, await Contar(waId));
    }

    [Fact]
    public async Task Evento_de_estado_se_ignora()
    {
        var http = _fabrica.CreateClient();
        var json = """
            {"object":"whatsapp_business_account","entry":[{"id":"1","changes":[{"field":"messages","value":{
              "messaging_product":"whatsapp","metadata":{"phone_number_id":"@PNID"},
              "statuses":[{"id":"wamid.ESTADO","status":"delivered","recipient_id":"5491100008001"}]}}]}]}
            """.Replace("@PNID", PhoneNumberIdClub);

        var r = await http.SendAsync(Post(json));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(0, await Contar("wamid.ESTADO"));
    }

    [Fact]
    public async Task Imagen_y_boton_se_guardan_con_su_tipo()
    {
        var http = _fabrica.CreateClient();
        var idImagen = $"wamid.{Guid.NewGuid():N}";
        var idBoton = $"wamid.{Guid.NewGuid():N}";
        string Envoltorio(string mensaje) => """
            {"object":"whatsapp_business_account","entry":[{"id":"1","changes":[{"field":"messages","value":{
              "messaging_product":"whatsapp","metadata":{"phone_number_id":"@PNID"},
              "messages":[@MSG]}}]}]}
            """.Replace("@PNID", PhoneNumberIdClub).Replace("@MSG", mensaje);

        await http.SendAsync(Post(Envoltorio("""{"from":"5491100008002","id":"@WAID","type":"image","image":{"id":"media-1","mime_type":"image/jpeg","caption":"mirá"}}""".Replace("@WAID", idImagen))));
        await http.SendAsync(Post(Envoltorio("""{"from":"5491100008002","id":"@WAID","type":"interactive","interactive":{"type":"button_reply","button_reply":{"id":"tomar:123","title":"Lo quiero"}}}""".Replace("@WAID", idBoton))));

        await using var db = postgres.CrearContexto();
        Assert.Equal("imagen", (await db.Mensajes.SingleAsync(m => m.WaMessageId == idImagen)).Tipo);
        var boton = await db.Mensajes.SingleAsync(m => m.WaMessageId == idBoton);
        Assert.Equal("boton", boton.Tipo);
        Assert.Contains("tomar:123", boton.Contenido);
    }
}
