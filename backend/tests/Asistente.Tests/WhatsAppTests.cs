using System.Text;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asistente.Tests;

public class FirmaWhatsAppTests
{
    private const string SecretoDePrueba = "secreto-de-prueba-inventado";
    private static readonly byte[] Cuerpo = Encoding.UTF8.GetBytes("{\"object\":\"whatsapp_business_account\"}");

    [Fact]
    public void Firma_valida_se_acepta()
    {
        var encabezado = FirmaWhatsApp.Encabezado(Cuerpo, SecretoDePrueba);

        Assert.True(FirmaWhatsApp.Verificar(Cuerpo, encabezado, SecretoDePrueba));
    }

    [Fact]
    public void Firma_calculada_con_otro_secreto_se_rechaza()
    {
        var encabezado = FirmaWhatsApp.Encabezado(Cuerpo, "otro-secreto");

        Assert.False(FirmaWhatsApp.Verificar(Cuerpo, encabezado, SecretoDePrueba));
    }

    [Fact]
    public void Cuerpo_modificado_se_rechaza()
    {
        var encabezado = FirmaWhatsApp.Encabezado(Cuerpo, SecretoDePrueba);
        var otroCuerpo = Encoding.UTF8.GetBytes("{\"object\":\"otro\"}");

        Assert.False(FirmaWhatsApp.Verificar(otroCuerpo, encabezado, SecretoDePrueba));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sha256=")]
    [InlineData("sha256=no-es-hexadecimal")]
    [InlineData("sha1=abcdef")]
    [InlineData("abcdef")]
    public void Encabezado_ausente_o_mal_formado_se_rechaza(string? encabezado)
    {
        Assert.False(FirmaWhatsApp.Verificar(Cuerpo, encabezado, SecretoDePrueba));
    }

    [Fact]
    public void Sin_secreto_configurado_se_rechaza_todo()
    {
        var encabezado = FirmaWhatsApp.Encabezado(Cuerpo, "");

        Assert.False(FirmaWhatsApp.Verificar(Cuerpo, encabezado, ""));
        Assert.False(FirmaWhatsApp.Verificar(Cuerpo, encabezado, null));
    }
}

[Collection("postgres")]
public class ClienteWhatsAppSimuladoTests(PostgresFixture pg)
{
    private ClienteWhatsApp Crear(AppDbContext db) => new(
        db,
        new HttpClient(new FallaSiSeUsa()),   // en modo simulado no debe haber ninguna llamada HTTP
        Options.Create(new OpcionesWhatsApp { Modo = "simulado" }),
        TimeProvider.System,
        NullLogger<ClienteWhatsApp>.Instance);

    [Fact]
    public async Task EnviarTexto_en_simulado_guarda_el_mensaje_sin_llamar_a_Meta()
    {
        await using var db = pg.CrearContexto();
        var negocio = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        var telefono = "549110000" + Random.Shared.Next(1000, 9999);

        var id = await Crear(db).EnviarTexto(negocio, telefono, "Hola, prueba");

        var guardado = await db.Mensajes.SingleAsync(m => m.WaMessageId == id);
        Assert.Equal("bot", guardado.Rol);
        Assert.Equal("texto", guardado.Tipo);
        Assert.Equal(telefono, guardado.Telefono);
        Assert.Contains("Hola, prueba", guardado.Contenido);
    }

    [Fact]
    public async Task DentroDeVentana24h_depende_del_ultimo_mensaje_del_cliente()
    {
        await using var db = pg.CrearContexto();
        var negocio = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        var cliente = Crear(db);
        var reciente = "549110001" + Random.Shared.Next(1000, 9999);
        var viejo = "549110002" + Random.Shared.Next(1000, 9999);
        var ahora = DateTime.UtcNow;
        db.Mensajes.AddRange(
            new Api.Nucleo.Mensaje { NegocioId = negocio.Id, Telefono = reciente, Rol = "cliente", Tipo = "texto", WaMessageId = "t." + Guid.NewGuid(), CreadoEn = ahora.AddHours(-2) },
            new Api.Nucleo.Mensaje { NegocioId = negocio.Id, Telefono = viejo, Rol = "cliente", Tipo = "texto", WaMessageId = "t." + Guid.NewGuid(), CreadoEn = ahora.AddHours(-25) });
        await db.SaveChangesAsync();

        Assert.True(await cliente.DentroDeVentana24h(negocio, reciente));
        Assert.False(await cliente.DentroDeVentana24h(negocio, viejo));
        Assert.False(await cliente.DentroDeVentana24h(negocio, "5491100009999"));
    }

    private class FallaSiSeUsa : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new InvalidOperationException("El modo simulado no debe llamar a Meta.");
    }
}
