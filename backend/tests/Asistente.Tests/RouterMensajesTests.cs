using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asistente.Tests;

[Collection("postgres")]
public class RouterMensajesTests(PostgresFixture postgres)
{
    private const string TelefonoStaffClub = "5491100000001";

    private class ConversadorFalso : IConversadorIA
    {
        public int Llamadas;
        public Task Responder(Negocio negocio, Contacto contacto, Mensaje mensaje, CancellationToken ct) { Llamadas++; return Task.CompletedTask; }
    }

    private class AlertasFalsas : IAlertasStaff
    {
        public int Llamadas;
        public Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct) { Llamadas++; return Task.CompletedTask; }
    }

    private class BotonesFalso : IManejadorBotones
    {
        public string TipoNegocio => "padel";
        public List<string> Recibidos { get; } = [];
        public Task<bool> Manejar(Negocio negocio, Contacto contacto, string botonId, CancellationToken ct)
        {
            Recibidos.Add(botonId);
            return Task.FromResult(botonId.StartsWith("tomar:"));
        }
    }

    private record Entorno(AppDbContext Db, RouterMensajes Router, ConversadorFalso Ia, AlertasFalsas Alertas, BotonesFalso Botones, Negocio Club);

    private async Task<Entorno> Crear()
    {
        var db = postgres.CrearContexto();
        var reloj = TimeProvider.System;
        var opciones = Options.Create(new OpcionesWhatsApp { Modo = "simulado" });
        var wa = new ClienteWhatsApp(db, new HttpClient(), opciones, reloj, NullLogger<ClienteWhatsApp>.Instance);
        var ia = new ConversadorFalso();
        var alertas = new AlertasFalsas();
        var botones = new BotonesFalso();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Panel:Url"] = "https://panel.prueba" }).Build();
        var router = new RouterMensajes(db, wa, [botones], ia, alertas, config, reloj, NullLogger<RouterMensajes>.Instance);
        var club = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        return new Entorno(db, router, ia, alertas, botones, club);
    }

    private static Mensaje Entrante(string telefono, string tipo, string contenido) => new()
    {
        Id = Guid.NewGuid(), NegocioId = AppDbContext.ClubId, Telefono = telefono, Rol = "cliente",
        WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = tipo, Contenido = contenido, CreadoEn = DateTime.UtcNow
    };

    private static Mensaje Texto(string telefono, string texto) => Entrante(telefono, "texto", $"{{\"texto\":\"{texto}\"}}");

    // Como el webhook: el mensaje entrante se guarda antes de procesarlo (abre la ventana de 24 h).
    private static async Task Procesar(Entorno e, Mensaje m)
    {
        e.Db.Mensajes.Add(m);
        await e.Db.SaveChangesAsync();
        await e.Router.Procesar(m, e.Club, null!, CancellationToken.None);
    }

    private async Task<List<Mensaje>> Enviados(string telefono)
    {
        await using var db = postgres.CrearContexto();
        return await db.Mensajes.AsNoTracking().Where(m => m.NegocioId == AppDbContext.ClubId && m.Telefono == telefono && m.Rol == "bot").ToListAsync();
    }

    // N2
    [Fact]
    public async Task Staff_recibe_el_link_al_panel_y_no_se_llama_a_la_IA()
    {
        var e = await Crear();

        await Procesar(e, Texto(TelefonoStaffClub, "hola"));

        var enviados = await Enviados(TelefonoStaffClub);
        Assert.Contains(enviados, m => m.Contenido.Contains("https://panel.prueba") && m.Contenido.Contains("panel"));
        Assert.Equal(0, e.Ia.Llamadas);
        Assert.False(await e.Db.Contactos.AnyAsync(c => c.Telefono == TelefonoStaffClub)); // el staff no es contacto
    }

    [Fact]
    public async Task Cliente_nuevo_se_crea_como_contacto_y_va_a_la_IA()
    {
        var e = await Crear();
        const string tel = "5491100008001";

        await Procesar(e, Texto(tel, "hola"));
        await Procesar(e, Texto(tel, "otra vez"));

        Assert.Equal(1, await e.Db.Contactos.CountAsync(c => c.Telefono == tel));
        Assert.Equal(2, e.Ia.Llamadas);
    }

    // N4
    [Theory]
    [InlineData("BAJA")]
    [InlineData("baja")]
    [InlineData("  Baja  ")]
    public async Task Baja_deja_al_contacto_sin_avisos_confirma_y_no_usa_IA(string texto)
    {
        var e = await Crear();
        var tel = $"54911000082{Math.Abs(texto.GetHashCode()) % 100:00}";
        var antes = DateTime.UtcNow.AddSeconds(-1);

        await Procesar(e, Texto(tel, texto));

        var c = await e.Db.Contactos.AsNoTracking().SingleAsync(x => x.Telefono == tel);
        Assert.False(c.AceptaAvisos);
        Assert.NotNull(c.BajaEn);
        Assert.True(c.BajaEn >= antes);
        Assert.Single(await Enviados(tel));
        Assert.Equal(0, e.Ia.Llamadas);
    }

    [Fact]
    public async Task Alta_despues_de_baja_vuelve_a_aceptar_avisos()
    {
        var e = await Crear();
        const string tel = "5491100008301";

        await Procesar(e, Texto(tel, "BAJA"));
        await Procesar(e, Texto(tel, "alta"));

        var c = await e.Db.Contactos.AsNoTracking().SingleAsync(x => x.Telefono == tel);
        Assert.True(c.AceptaAvisos);
        Assert.NotNull(c.AceptaAvisosEn);
        Assert.Null(c.BajaEn);
        Assert.Equal(2, (await Enviados(tel)).Count);
        Assert.Equal(0, e.Ia.Llamadas);
    }

    [Fact]
    public async Task Texto_que_solo_contiene_baja_no_da_de_baja()
    {
        var e = await Crear();
        const string tel = "5491100008401";

        await Procesar(e, Texto(tel, "quiero la baja de mi turno"));

        var c = await e.Db.Contactos.AsNoTracking().SingleAsync(x => x.Telefono == tel);
        Assert.Null(c.BajaEn);
        Assert.Equal(1, e.Ia.Llamadas);
    }

    // Botones
    [Fact]
    public async Task Boton_reconocido_lo_resuelve_la_vertical_sin_IA()
    {
        var e = await Crear();

        await Procesar(e, Entrante("5491100008501", "boton", "{\"id\":\"tomar:123\",\"titulo\":\"Tomar\"}"));

        Assert.Equal(["tomar:123"], e.Botones.Recibidos);
        Assert.Equal(0, e.Ia.Llamadas);
    }

    [Fact]
    public async Task Boton_desconocido_sigue_el_flujo_normal()
    {
        var e = await Crear();

        await Procesar(e, Entrante("5491100008502", "boton", "{\"id\":\"otro:1\",\"titulo\":\"Otro\"}"));

        Assert.Equal(1, e.Ia.Llamadas);
    }

    // Pausados
    [Fact]
    public async Task Contacto_pausado_alerta_una_vez_cada_30_minutos_y_no_usa_IA()
    {
        var e = await Crear();
        const string tel = "5491100008601";
        e.Db.Contactos.Add(new Contacto
        {
            NegocioId = AppDbContext.ClubId, Telefono = tel, CreadoEn = DateTime.UtcNow, PausadoHasta = DateTime.UtcNow.AddHours(6)
        });
        await e.Db.SaveChangesAsync();

        await Procesar(e, Texto(tel, "hola?"));
        await Procesar(e, Texto(tel, "¿hay alguien?"));

        Assert.Equal(1, e.Alertas.Llamadas);
        Assert.Equal(0, e.Ia.Llamadas);

        var c = await e.Db.Contactos.SingleAsync(x => x.Telefono == tel);
        c.UltimaAlertaEn = DateTime.UtcNow.AddMinutes(-31);
        await e.Db.SaveChangesAsync();

        await Procesar(e, Texto(tel, "sigo acá"));

        Assert.Equal(2, e.Alertas.Llamadas);
        Assert.Equal(0, e.Ia.Llamadas);
    }

    [Fact]
    public async Task Pausa_vencida_vuelve_a_la_IA()
    {
        var e = await Crear();
        const string tel = "5491100008602";
        e.Db.Contactos.Add(new Contacto
        {
            NegocioId = AppDbContext.ClubId, Telefono = tel, CreadoEn = DateTime.UtcNow, PausadoHasta = DateTime.UtcNow.AddMinutes(-1)
        });
        await e.Db.SaveChangesAsync();

        await Procesar(e, Texto(tel, "hola"));

        Assert.Equal(1, e.Ia.Llamadas);
        Assert.Equal(0, e.Alertas.Llamadas);
    }

    [Fact]
    public async Task Baja_funciona_aunque_el_contacto_este_pausado()
    {
        var e = await Crear();
        const string tel = "5491100008603";
        e.Db.Contactos.Add(new Contacto
        {
            NegocioId = AppDbContext.ClubId, Telefono = tel, CreadoEn = DateTime.UtcNow, PausadoHasta = DateTime.UtcNow.AddHours(6)
        });
        await e.Db.SaveChangesAsync();

        await Procesar(e, Texto(tel, "BAJA"));

        Assert.NotNull((await e.Db.Contactos.AsNoTracking().SingleAsync(x => x.Telefono == tel)).BajaEn);
        Assert.Equal(0, e.Alertas.Llamadas);
    }
}
