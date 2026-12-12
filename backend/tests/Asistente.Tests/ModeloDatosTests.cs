using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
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
        cmd.Parameters.AddWithValue("t", new[] { "negocios", "staff", "contactos", "mensajes", "solicitudes", "uso_ia" });

        Assert.Equal(6L, await cmd.ExecuteScalarAsync());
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
}
