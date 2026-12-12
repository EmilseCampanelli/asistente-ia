using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Router;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asistente.Tests;

[Collection("postgres")]
public class ProcesadorMensajesTests(PostgresFixture postgres)
{
    /// <summary>Router de prueba: registra el orden y puede fallar o demorar según el texto.</summary>
    private class RouterFalso : IRouterMensajes
    {
        public List<string> Orden { get; } = [];

        public async Task Procesar(Mensaje mensaje, Negocio negocio, IServiceProvider servicios, CancellationToken ct)
        {
            if (mensaje.Contenido.Contains("falla")) throw new InvalidOperationException("con datos personales");
            if (mensaje.Contenido.Contains("lento")) await Task.Delay(300, ct);
            lock (Orden) Orden.Add(mensaje.Contenido.Split('"')[3]);
        }
    }

    private WebApplicationFactory<Program> Fabrica(RouterFalso router) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Db", postgres.ConnectionString);
            b.UseSetting("WhatsApp:Modo", "simulado");
            b.ConfigureServices(s => s.AddSingleton<IRouterMensajes>(router));
        });

    private async Task<Guid> Insertar(string telefono, string texto, DateTime creadoEn, string rol = "cliente")
    {
        await using var db = postgres.CrearContexto();
        var m = new Mensaje
        {
            Id = Guid.NewGuid(), NegocioId = AppDbContext.ClubId, Telefono = telefono, Rol = rol,
            WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "texto", Contenido = $"{{\"texto\":\"{texto}\"}}", CreadoEn = creadoEn
        };
        db.Mensajes.Add(m);
        await db.SaveChangesAsync();
        return m.Id;
    }

    private async Task<Mensaje> EsperarProcesado(Guid id)
    {
        for (var i = 0; i < 100; i++)
        {
            await using var db = postgres.CrearContexto();
            var m = await db.Mensajes.AsNoTracking().SingleAsync(x => x.Id == id);
            if (m.ProcesadoEn is not null) return m;
            await Task.Delay(100);
        }
        throw new TimeoutException("El mensaje no se procesó");
    }

    [Fact]
    public async Task Mensaje_sin_procesar_se_procesa_al_arrancar()
    {
        var ahora = DateTime.UtcNow;
        var reciente = await Insertar("5491100009001", "pendiente-reciente", ahora.AddHours(-2));
        var viejo = await Insertar("5491100009001", "pendiente-viejo", ahora.AddHours(-30));
        var delBot = await Insertar("5491100009001", "del-bot", ahora.AddHours(-1), rol: "bot");
        var router = new RouterFalso();

        using var fabrica = Fabrica(router);
        _ = fabrica.Server; // arranca la aplicación y el worker

        var procesado = await EsperarProcesado(reciente);

        Assert.NotNull(procesado.ProcesadoEn);
        await using var db = postgres.CrearContexto();
        Assert.Null((await db.Mensajes.SingleAsync(m => m.Id == viejo)).ProcesadoEn);   // fuera de las 24 h
        Assert.Null((await db.Mensajes.SingleAsync(m => m.Id == delBot)).ProcesadoEn);  // no es de cliente
    }

    [Fact]
    public async Task Mensajes_del_mismo_telefono_se_procesan_en_orden_aunque_el_primero_demore()
    {
        var ahora = DateTime.UtcNow;
        var router = new RouterFalso();
        using var fabrica = Fabrica(router);
        _ = fabrica.Server;
        var cola = fabrica.Services.GetRequiredService<ColaMensajes>();

        var primero = await Insertar("5491100009002", "lento-1", ahora.AddMinutes(-3));
        var segundo = await Insertar("5491100009002", "rapido-2", ahora.AddMinutes(-2));
        cola.Encolar(primero);
        cola.Encolar(segundo);

        await EsperarProcesado(segundo);

        lock (router.Orden)
            Assert.Equal(["lento-1", "rapido-2"], router.Orden.Where(o => o.EndsWith("-1") || o.EndsWith("-2")));
    }

    [Fact]
    public async Task Si_el_router_falla_guarda_el_error_sin_datos_y_no_marca_procesado()
    {
        var router = new RouterFalso();
        using var fabrica = Fabrica(router);
        _ = fabrica.Server;
        var cola = fabrica.Services.GetRequiredService<ColaMensajes>();

        var fallido = await Insertar("5491100009003", "falla", DateTime.UtcNow);
        var siguiente = await Insertar("5491100009003", "sigue-ok", DateTime.UtcNow.AddSeconds(1));
        cola.Encolar(fallido);
        cola.Encolar(siguiente);

        await EsperarProcesado(siguiente); // un error no frena los mensajes que siguen

        await using var db = postgres.CrearContexto();
        var m = await db.Mensajes.SingleAsync(x => x.Id == fallido);
        Assert.Null(m.ProcesadoEn);
        Assert.Equal("InvalidOperationException", m.Error);
    }
}
