using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Alertas;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asistente.Tests;

/// <summary>N3: derivar a una persona y alertar al staff. WhatsApp en modo simulado, sin llamadas reales.</summary>
[Collection("postgres")]
public class AlertasTests(PostgresFixture postgres)
{
    private class ConversadorFalso : IConversadorIA
    {
        public int Llamadas;
        public Task Responder(Negocio negocio, Contacto contacto, Mensaje mensaje, CancellationToken ct) { Llamadas++; return Task.CompletedTask; }
    }

    private record Entorno(AppDbContext Db, AlertasStaff Alertas, DerivadorAHumano Derivador, RouterMensajes Router, ConversadorFalso Ia, Negocio Club);

    private async Task<Entorno> Crear()
    {
        var db = postgres.CrearContexto();
        var reloj = TimeProvider.System;
        var wa = new ClienteWhatsApp(db, new HttpClient(), Options.Create(new OpcionesWhatsApp { Modo = "simulado" }), reloj, NullLogger<ClienteWhatsApp>.Instance);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Panel:Url"] = "https://panel.prueba" }).Build();
        var alertas = new AlertasStaff(db, wa, NullLogger<AlertasStaff>.Instance);
        var derivador = new DerivadorAHumano(db, wa, alertas, config, reloj);
        var ia = new ConversadorFalso();
        var router = new RouterMensajes(db, wa, [], ia, alertas, config, reloj, NullLogger<RouterMensajes>.Instance);
        var club = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        return new Entorno(db, alertas, derivador, router, ia, club);
    }

    private static string TelefonoNuevo() => "54911" + Random.Shared.NextInt64(10000000, 99999999);

    private async Task<Staff> AgregarStaff(Entorno e, bool recibeAlertas = true, string? telefono = "nuevo")
    {
        var staff = new Staff
        {
            NegocioId = e.Club.Id, Nombre = "Staff de prueba", RecibeAlertas = recibeAlertas, Rol = "staff",
            Telefono = telefono == "nuevo" ? TelefonoNuevo() : telefono
        };
        e.Db.Staff.Add(staff);
        await e.Db.SaveChangesAsync();
        return staff;
    }

    private async Task<Contacto> AgregarContacto(Entorno e)
    {
        var contacto = new Contacto { NegocioId = e.Club.Id, Telefono = TelefonoNuevo(), CreadoEn = DateTime.UtcNow };
        e.Db.Contactos.Add(contacto);
        await e.Db.SaveChangesAsync();
        await ClienteEscribio(e, contacto.Telefono, DateTime.UtcNow.AddMinutes(-5)); // abre la ventana de 24 h
        return contacto;
    }

    private async Task<List<Mensaje>> Enviados(string telefono)
    {
        await using var db = postgres.CrearContexto();
        return await db.Mensajes.AsNoTracking().Where(m => m.NegocioId == AppDbContext.ClubId && m.Telefono == telefono && m.Rol == "bot").ToListAsync();
    }

    private async Task ClienteEscribio(Entorno e, string telefono, DateTime creadoEn)
    {
        e.Db.Mensajes.Add(new Mensaje
        {
            NegocioId = e.Club.Id, Telefono = telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}",
            Tipo = "texto", Contenido = "{\"texto\":\"hola\"}", CreadoEn = creadoEn
        });
        await e.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task Dentro_de_la_ventana_de_24h_la_alerta_es_texto_con_el_link()
    {
        var e = await Crear();
        var staff = await AgregarStaff(e);
        await ClienteEscribio(e, staff.Telefono!, DateTime.UtcNow.AddHours(-2));

        await e.Alertas.AlertarStaff(e.Club, "Aviso de prueba", "https://panel.prueba", CancellationToken.None);

        var enviado = Assert.Single(await Enviados(staff.Telefono!));
        Assert.Equal("texto", enviado.Tipo);
        Assert.Contains("https://panel.prueba", enviado.Contenido);
    }

    [Fact]
    public async Task Fuera_de_la_ventana_la_alerta_usa_la_plantilla_alerta_staff()
    {
        var e = await Crear();
        var staff = await AgregarStaff(e);
        await ClienteEscribio(e, staff.Telefono!, DateTime.UtcNow.AddHours(-30));

        await e.Alertas.AlertarStaff(e.Club, "Aviso de prueba", "https://panel.prueba", CancellationToken.None);

        var enviado = Assert.Single(await Enviados(staff.Telefono!));
        Assert.Equal("plantilla", enviado.Tipo);
        Assert.Contains("alerta_staff", enviado.Contenido);
    }

    [Fact]
    public async Task Solo_se_alerta_al_staff_que_recibe_alertas_y_tiene_telefono()
    {
        var e = await Crear();
        var apagado = await AgregarStaff(e, recibeAlertas: false);
        var sinTelefono = await AgregarStaff(e, telefono: null);
        var activo = await AgregarStaff(e);

        await e.Alertas.AlertarStaff(e.Club, "Aviso de prueba", "https://panel.prueba", CancellationToken.None);

        Assert.Empty(await Enviados(apagado.Telefono!));
        Assert.Single(await Enviados(activo.Telefono!));
        Assert.Null(sinTelefono.Telefono); // no hay a quién escribirle y no rompe el resto
    }

    // N3: se deriva -> alerta al staff con link, aviso al cliente, pausa de 12 h
    [Fact]
    public async Task Derivar_pausa_12h_alerta_al_staff_y_avisa_al_cliente()
    {
        var e = await Crear();
        var staff = await AgregarStaff(e);
        var contacto = await AgregarContacto(e);

        await e.Derivador.Derivar(e.Club, contacto, "Quiere hablar de una cancha fija", CancellationToken.None);

        await using var db = postgres.CrearContexto();
        var guardado = await db.Contactos.SingleAsync(c => c.Id == contacto.Id);
        Assert.InRange(guardado.PausadoHasta!.Value, DateTime.UtcNow.AddHours(11.9), DateTime.UtcNow.AddHours(12.1));
        Assert.NotNull(guardado.UltimaAlertaEn);

        var alerta = Assert.Single(await Enviados(staff.Telefono!));
        Assert.Contains("https://panel.prueba", alerta.Contenido);
        Assert.Contains("cancha fija", alerta.Contenido);

        var alCliente = Assert.Single(await Enviados(contacto.Telefono));
        Assert.Contains($"Le avisé a {e.Club.Nombre}, te van a responder por acá", alCliente.Contenido);
    }

    [Fact]
    public async Task La_tool_derivar_a_humano_deriva_y_avisa_a_quien_conversa()
    {
        var e = await Crear();
        var staff = await AgregarStaff(e);
        var contacto = await AgregarContacto(e);
        var derivado = false;

        var tool = e.Derivador.CrearTool(e.Club, contacto, () => derivado = true);
        await tool.InvokeAsync(new Microsoft.Extensions.AI.AIFunctionArguments { ["resumen"] = "Pide hablar con alguien" });

        Assert.Equal("derivar_a_humano", tool.Name);
        Assert.True(derivado);
        Assert.Single(await Enviados(staff.Telefono!));
        Assert.Single(await Enviados(contacto.Telefono));
        Assert.True(contacto.PausadoHasta > DateTime.UtcNow.AddHours(11));
    }

    // N3: el cliente vuelve a escribir en las 12 h -> el bot no conversa y se alerta como máximo cada 30 minutos
    [Fact]
    public async Task Tras_derivar_el_cliente_vuelve_a_escribir_el_bot_no_conversa_y_la_alerta_no_se_repite_antes_de_30_min()
    {
        var e = await Crear();
        var staff = await AgregarStaff(e);
        var contacto = await AgregarContacto(e);
        await e.Derivador.Derivar(e.Club, contacto, "resumen", CancellationToken.None);
        var antes = (await Enviados(staff.Telefono!)).Count; // la alerta de la derivación

        async Task Procesar(Mensaje m)
        {
            e.Db.Mensajes.Add(m);
            await e.Db.SaveChangesAsync();
            await e.Router.Procesar(m, e.Club, null!, CancellationToken.None);
        }

        Mensaje Nuevo() => new()
        {
            Id = Guid.NewGuid(), NegocioId = e.Club.Id, Telefono = contacto.Telefono, Rol = "cliente",
            WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "texto", Contenido = "{\"texto\":\"¿hay novedades?\"}", CreadoEn = DateTime.UtcNow
        };
        await Procesar(Nuevo());
        await Procesar(Nuevo());

        Assert.Equal(0, e.Ia.Llamadas);
        Assert.Equal(antes, (await Enviados(staff.Telefono!)).Count);

        // Pasados 30 minutos desde la última alerta, se vuelve a avisar.
        var guardado = await e.Db.Contactos.SingleAsync(c => c.Id == contacto.Id);
        guardado.UltimaAlertaEn = DateTime.UtcNow.AddMinutes(-31);
        await e.Db.SaveChangesAsync();
        await Procesar(Nuevo());

        Assert.Equal(antes + 1, (await Enviados(staff.Telefono!)).Count);
        Assert.Equal(0, e.Ia.Llamadas);
    }
}
