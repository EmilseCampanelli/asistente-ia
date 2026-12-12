using Asistente.Api.Datos;
using Asistente.Api.Padel;
using Asistente.Api.Tareas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Asistente.Tests;

/// <summary>Caso 9 de la spec 002: la tarea programada vence los ofrecimientos pasados. Reloj fijo, Postgres real.</summary>
[Collection("postgres")]
public class PadelVencimientoTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 16, 15, 0, 0, TimeSpan.Zero);

    private class RelojFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }

    private VencerTurnosLiberados CrearTarea()
    {
        var servicios = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseNpgsql(postgres.ConnectionString))
            .BuildServiceProvider();
        return new VencerTurnosLiberados(servicios.GetRequiredService<IServiceScopeFactory>(), new RelojFijo(Ahora),
            NullLogger<VencerTurnosLiberados>.Instance);
    }

    private async Task<Guid> Crear(string estado, TimeSpan venceDesdeAhora)
    {
        await using var db = postgres.CrearContexto();
        var t = new TurnoLiberado
        {
            Id = Guid.NewGuid(), NegocioId = AppDbContext.ClubId, Cancha = "Cancha 1", Fecha = new DateOnly(2026, 12, 17),
            Hora = new TimeOnly(20, 0), Estado = estado, VenceEn = Ahora.UtcDateTime + venceDesdeAhora, CreadoEn = Ahora.UtcDateTime
        };
        db.TurnosLiberados.Add(t);
        await db.SaveChangesAsync();
        return t.Id;
    }

    private async Task<string> Estado(Guid id)
    {
        await using var db = postgres.CrearContexto();
        return (await db.TurnosLiberados.AsNoTracking().SingleAsync(t => t.Id == id)).Estado;
    }

    private async Task Limpiar()
    {
        await using var db = postgres.CrearContexto();
        await db.TurnosLiberados.Where(t => t.NegocioId == AppDbContext.ClubId).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task Caso9_vence_solo_los_ofrecidos_con_vence_en_pasado()
    {
        await Limpiar();
        var pasado = await Crear("ofrecido", TimeSpan.FromMinutes(-1));
        var justo = await Crear("ofrecido", TimeSpan.Zero);
        var futuro = await Crear("ofrecido", TimeSpan.FromMinutes(30));
        var tomado = await Crear("tomado", TimeSpan.FromHours(-2));
        var cancelado = await Crear("cancelado", TimeSpan.FromHours(-2));

        var tarea = CrearTarea();
        Assert.Equal(2, await tarea.Vencer(CancellationToken.None));

        Assert.Equal("vencido", await Estado(pasado));
        Assert.Equal("vencido", await Estado(justo));
        Assert.Equal("ofrecido", await Estado(futuro));
        Assert.Equal("tomado", await Estado(tomado));
        Assert.Equal("cancelado", await Estado(cancelado));

        // Idempotente: una segunda pasada no encuentra nada más.
        Assert.Equal(0, await tarea.Vencer(CancellationToken.None));
        await Limpiar();
    }

    [Fact]
    public async Task El_servicio_vence_al_arrancar_y_se_detiene_rapido()
    {
        await Limpiar();
        var pasado = await Crear("ofrecido", TimeSpan.FromMinutes(-5));
        var tarea = CrearTarea();

        await tarea.StartAsync(CancellationToken.None);
        var limite = DateTime.UtcNow.AddSeconds(10);
        while (await Estado(pasado) != "vencido" && DateTime.UtcNow < limite) await Task.Delay(50);
        await tarea.StopAsync(new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token);

        Assert.Equal("vencido", await Estado(pasado));
        await Limpiar();
    }
}
