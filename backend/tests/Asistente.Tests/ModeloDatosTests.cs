using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Padel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Asistente.Tests;

[Collection("postgres")]
public class ModeloDatosTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Migracion_deja_un_club_y_un_taller_con_un_staff_cada_uno()
    {
        await using var db = postgres.CrearContexto();

        var negocios = await db.Negocios.Include(n => n.Staff).OrderBy(n => n.Tipo).ToListAsync();

        Assert.Equal(["padel", "taller"], negocios.Select(n => n.Tipo));
        Assert.All(negocios, n => Assert.Single(n.Staff));
    }

    [Fact]
    public async Task Todas_las_tablas_tienen_RLS_activado()
    {
        await using var conexion = new NpgsqlConnection(postgres.ConnectionString);
        await conexion.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "select count(*) from pg_tables where schemaname = 'public' and tablename = any(@t) and rowsecurity",
            conexion);
        cmd.Parameters.AddWithValue("t", new[] { "negocios", "staff", "contactos", "mensajes", "solicitudes", "uso_ia",
            "padel_preferencias", "padel_turnos_liberados", "padel_ofertas" });

        Assert.Equal(9L, await cmd.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Solicitud_toma_valores_por_defecto_y_numero_correlativo()
    {
        await using var db = postgres.CrearContexto();
        var contacto = new Contacto { NegocioId = AppDbContext.ClubId, Telefono = "5491100009001" };
        db.Contactos.Add(contacto);
        await db.SaveChangesAsync();

        var s1 = new Solicitud { NegocioId = AppDbContext.ClubId, ContactoId = contacto.Id };
        var s2 = new Solicitud { NegocioId = AppDbContext.ClubId, ContactoId = contacto.Id };
        db.Solicitudes.Add(s1);
        await db.SaveChangesAsync();
        db.Solicitudes.Add(s2);
        await db.SaveChangesAsync();

        Assert.Equal("pendiente", s1.Estado);
        Assert.Equal(s1.Numero + 1, s2.Numero);
    }

    [Fact]
    public async Task Mensaje_con_wa_message_id_repetido_se_rechaza()
    {
        await using var db = postgres.CrearContexto();
        Mensaje Nuevo() => new()
        {
            NegocioId = AppDbContext.ClubId, Telefono = "5491100009002", Rol = "cliente",
            WaMessageId = "wamid.PRUEBA-DUP", Tipo = "texto", Contenido = "{}"
        };
        db.Mensajes.Add(Nuevo());
        await db.SaveChangesAsync();

        db.Mensajes.Add(Nuevo());
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Tipo_de_negocio_invalido_se_rechaza()
    {
        await using var db = postgres.CrearContexto();
        db.Negocios.Add(new Negocio { Nombre = "X", Tipo = "otro", WaPhoneNumberId = "999" });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Club_de_prueba_tiene_info_completa_y_config()
    {
        await using var db = postgres.CrearContexto();
        var club = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.ClubId);

        using var info = System.Text.Json.JsonDocument.Parse(club.Info);
        foreach (var campo in new[] { "direccion", "horario", "duracion_turno_min", "canchas", "precios", "clases", "otros" })
            Assert.True(info.RootElement.TryGetProperty(campo, out _), $"falta {campo} en info");
        Assert.Equal(4, info.RootElement.GetProperty("canchas").GetArrayLength());

        using var config = System.Text.Json.JsonDocument.Parse(club.Config);
        Assert.Equal(20, config.RootElement.GetProperty("max_avisos_por_turno").GetInt32());
        Assert.Equal(1, config.RootElement.GetProperty("max_avisos_por_dia_por_jugador").GetInt32());
        Assert.Equal(60, config.RootElement.GetProperty("vence_min_antes").GetInt32());
    }

    [Fact]
    public async Task Hay_10_jugadores_de_prueba_con_consentimiento_y_preferencias()
    {
        await using var db = postgres.CrearContexto();
        var ids = DatosPruebaPadel.Jugadores().Select(j => j.Id).ToList();

        var jugadores = await db.Contactos.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync();
        var prefs = await db.Preferencias.AsNoTracking().Where(p => ids.Contains(p.ContactoId)).ToListAsync();

        Assert.Equal(10, jugadores.Count);
        Assert.All(jugadores, j =>
        {
            Assert.Equal(AppDbContext.ClubId, j.NegocioId);
            Assert.True(j.AceptaAvisos);
            Assert.NotNull(j.AceptaAvisosEn);
            Assert.Null(j.BajaEn);
            Assert.Contains(prefs, p => p.ContactoId == j.Id);
        });
        Assert.All(prefs, p => Assert.True(p.HoraDesde < p.HoraHasta));
    }

    [Fact]
    public async Task Turno_liberado_toma_estado_borrador_y_numero_correlativo()
    {
        await using var db = postgres.CrearContexto();
        TurnoLiberado Nuevo() => new()
        {
            NegocioId = AppDbContext.ClubId, Cancha = "Cancha 1",
            Fecha = new DateOnly(2026, 12, 20), Hora = new TimeOnly(20, 0), VenceEn = DateTime.UtcNow.AddHours(2)
        };
        var t1 = Nuevo();
        db.TurnosLiberados.Add(t1);
        await db.SaveChangesAsync();
        var t2 = Nuevo();
        db.TurnosLiberados.Add(t2);
        await db.SaveChangesAsync();

        Assert.Equal("borrador", t1.Estado);
        Assert.Equal(t1.Numero + 1, t2.Numero);
    }

    [Fact]
    public async Task Turno_liberado_con_estado_invalido_se_rechaza()
    {
        await using var db = postgres.CrearContexto();
        db.TurnosLiberados.Add(new TurnoLiberado
        {
            NegocioId = AppDbContext.ClubId, Cancha = "Cancha 2", Estado = "inventado",
            Fecha = new DateOnly(2026, 12, 20), Hora = new TimeOnly(20, 0), VenceEn = DateTime.UtcNow.AddHours(2)
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Preferencia_con_dia_fuera_de_rango_se_rechaza()
    {
        await using var db = postgres.CrearContexto();
        db.Preferencias.Add(new Preferencia
        {
            ContactoId = DatosPruebaPadel.IdJugador(1), DiaSemana = 7,
            HoraDesde = new TimeOnly(19, 0), HoraHasta = new TimeOnly(21, 0)
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Oferta_repetida_para_el_mismo_turno_y_contacto_se_rechaza()
    {
        await using var db = postgres.CrearContexto();
        var turno = new TurnoLiberado
        {
            NegocioId = AppDbContext.ClubId, Cancha = "Cancha 3",
            Fecha = new DateOnly(2026, 12, 21), Hora = new TimeOnly(19, 0), VenceEn = DateTime.UtcNow.AddHours(2)
        };
        db.TurnosLiberados.Add(turno);
        await db.SaveChangesAsync();
        db.Ofertas.Add(new Oferta { TurnoLiberadoId = turno.Id, ContactoId = DatosPruebaPadel.IdJugador(2) });
        await db.SaveChangesAsync();

        await using var db2 = postgres.CrearContexto();
        db2.Ofertas.Add(new Oferta { TurnoLiberadoId = turno.Id, ContactoId = DatosPruebaPadel.IdJugador(2) });
        await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
    }
}
