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
        db.Mensajes.Add(new Api.Nucleo.Mensaje { NegocioId = negocio.Id, Telefono = telefono, Rol = "cliente", Tipo = "texto", WaMessageId = "t." + Guid.NewGuid(), CreadoEn = DateTime.UtcNow });
        await db.SaveChangesAsync();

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

    private static string TelefonoNuevo() => "54911" + Random.Shared.NextInt64(10000000, 99999999);

    private static async Task<string> AgregarContacto(AppDbContext db, bool aceptaAvisos, DateTime? bajaEn)
    {
        var telefono = TelefonoNuevo();
        db.Contactos.Add(new Api.Nucleo.Contacto
        {
            NegocioId = AppDbContext.ClubId, Telefono = telefono, AceptaAvisos = aceptaAvisos, BajaEn = bajaEn, CreadoEn = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return telefono;
    }

    // N4: a un contacto dado de baja nunca se le envía una plantilla de aviso
    [Fact]
    public async Task EnviarPlantilla_no_envia_a_un_contacto_dado_de_baja()
    {
        await using var db = pg.CrearContexto();
        var negocio = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        var telefono = await AgregarContacto(db, aceptaAvisos: false, bajaEn: DateTime.UtcNow.AddDays(-1));

        var id = await Crear(db).EnviarPlantilla(negocio, telefono, "aviso_prueba", ["x"]);

        Assert.Null(id);
        Assert.False(await db.Mensajes.AnyAsync(m => m.Telefono == telefono));
    }

    [Fact]
    public async Task EnviarPlantilla_no_envia_si_el_contacto_no_acepto_avisos_ni_si_no_existe()
    {
        await using var db = pg.CrearContexto();
        var negocio = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        var sinConsentimiento = await AgregarContacto(db, aceptaAvisos: false, bajaEn: null);
        var desconocido = TelefonoNuevo();
        var cliente = Crear(db);

        Assert.Null(await cliente.EnviarPlantilla(negocio, sinConsentimiento, "aviso_prueba"));
        Assert.Null(await cliente.EnviarPlantilla(negocio, desconocido, "aviso_prueba"));
        Assert.False(await db.Mensajes.AnyAsync(m => m.Telefono == sinConsentimiento || m.Telefono == desconocido));
    }

    [Fact]
    public async Task EnviarPlantilla_envia_a_un_contacto_que_acepto_avisos_aunque_este_fuera_de_la_ventana()
    {
        await using var db = pg.CrearContexto();
        var negocio = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        var telefono = await AgregarContacto(db, aceptaAvisos: true, bajaEn: null);

        var id = await Crear(db).EnviarPlantilla(negocio, telefono, "aviso_prueba", ["x"]);

        Assert.NotNull(id);
        Assert.Equal("plantilla", (await db.Mensajes.SingleAsync(m => m.WaMessageId == id)).Tipo);
    }

    [Fact]
    public async Task EnviarPlantilla_a_un_telefono_del_staff_no_pasa_por_la_regla_de_consentimiento()
    {
        await using var db = pg.CrearContexto();
        var negocio = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        var telefono = TelefonoNuevo();
        var staff = new Api.Nucleo.Staff { NegocioId = negocio.Id, Nombre = "Staff de prueba", Telefono = telefono };
        db.Staff.Add(staff);
        await db.SaveChangesAsync();

        try { Assert.NotNull(await Crear(db).EnviarPlantilla(negocio, telefono, "alerta_staff", ["a", "b"])); }
        finally { db.Staff.Remove(staff); await db.SaveChangesAsync(); }  // otras pruebas esperan un solo staff
    }

    [Fact]
    public async Task Texto_y_botones_fuera_de_la_ventana_de_24h_se_rechazan()
    {
        await using var db = pg.CrearContexto();
        var negocio = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        var telefono = await AgregarContacto(db, aceptaAvisos: true, bajaEn: null);
        db.Mensajes.Add(new Api.Nucleo.Mensaje { NegocioId = negocio.Id, Telefono = telefono, Rol = "cliente", Tipo = "texto", WaMessageId = "t." + Guid.NewGuid(), CreadoEn = DateTime.UtcNow.AddHours(-30) });
        await db.SaveChangesAsync();
        var cliente = Crear(db);

        await Assert.ThrowsAsync<VentanaCerradaException>(() => cliente.EnviarTexto(negocio, telefono, "hola"));
        await Assert.ThrowsAsync<VentanaCerradaException>(() => cliente.EnviarBotones(negocio, telefono, "hola", [new BotonRespuesta("a", "A")]));
        Assert.False(await db.Mensajes.AnyAsync(m => m.Telefono == telefono && m.Rol == "bot"));
    }

    private class FallaSiSeUsa: HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new InvalidOperationException("El modo simulado no debe llamar a Meta.");
    }
}
