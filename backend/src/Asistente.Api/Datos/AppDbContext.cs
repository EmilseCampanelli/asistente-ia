using System.Text.RegularExpressions;
using Asistente.Api.Nucleo;
using Asistente.Api.Padel;
using Asistente.Api.Taller;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Datos;

public class AppDbContext(DbContextOptions<AppDbContext> opciones) : DbContext(opciones)
{
    public DbSet<Negocio> Negocios => Set<Negocio>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<Contacto> Contactos => Set<Contacto>();
    public DbSet<Mensaje> Mensajes => Set<Mensaje>();
    public DbSet<Solicitud> Solicitudes => Set<Solicitud>();
    public DbSet<UsoIa> UsoIa => Set<UsoIa>();
    public DbSet<Preferencia> Preferencias => Set<Preferencia>();
    public DbSet<TurnoLiberado> TurnosLiberados => Set<TurnoLiberado>();
    public DbSet<Oferta> Ofertas => Set<Oferta>();
    public DbSet<Vehiculo> Vehiculos => Set<Vehiculo>();
    public DbSet<Orden> Ordenes => Set<Orden>();
    public DbSet<Diagnostico> Diagnosticos => Set<Diagnostico>();

    // Datos de prueba (inventados): un club y un taller con un staff cada uno.
    public static readonly Guid ClubId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid TallerId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTime FechaSemilla = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<Negocio>(e =>
        {
            e.ToTable("negocios", t => t.HasCheckConstraint("ck_negocios_tipo", "tipo in ('padel', 'taller')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.ZonaHoraria).HasDefaultValue("America/Argentina/Buenos_Aires");
            e.Property(x => x.Info).HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb");
            e.Property(x => x.Config).HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb");
            e.Property(x => x.Activo).HasDefaultValue(true);
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.HasIndex(x => x.WaPhoneNumberId).IsUnique();

            e.HasData(
                new Negocio { Id = ClubId, Nombre = "Club de Prueba", Tipo = "padel", WaPhoneNumberId = "100000000000001", Info = DatosPruebaPadel.InfoClub, Config = DatosPruebaPadel.ConfigClub, CreadoEn = FechaSemilla },
                new Negocio { Id = TallerId, Nombre = "Taller de Prueba", Tipo = "taller", WaPhoneNumberId = "100000000000002", Info = DatosPruebaTaller.InfoTaller, Config = DatosPruebaTaller.ConfigTaller, CreadoEn = FechaSemilla });
        });

        mb.Entity<Staff>(e =>
        {
            e.ToTable("staff", t => t.HasCheckConstraint("ck_staff_rol", "rol in ('dueno', 'staff')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.Rol).HasDefaultValue("staff");
            e.Property(x => x.RecibeAlertas).HasDefaultValue(true);
            e.HasIndex(x => x.UsuarioId).IsUnique();
            e.HasIndex(x => new { x.NegocioId, x.Telefono }).IsUnique();
            e.HasOne(x => x.Negocio).WithMany(n => n.Staff).HasForeignKey(x => x.NegocioId).OnDelete(DeleteBehavior.Cascade);

            e.HasData(
                new Staff { Id = Guid.Parse("11111111-1111-1111-1111-aaaaaaaaaaaa"), NegocioId = ClubId, Nombre = "Staff Club Prueba", Telefono = "5491100000001", Rol = "dueno", RecibeAlertas = true },
                new Staff { Id = Guid.Parse("22222222-2222-2222-2222-aaaaaaaaaaaa"), NegocioId = TallerId, Nombre = "Staff Taller Prueba", Telefono = "5491100000002", Rol = "dueno", RecibeAlertas = true });
        });

        mb.Entity<Contacto>(e =>
        {
            e.ToTable("contactos");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.AceptaAvisos).HasDefaultValue(false);
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.HasIndex(x => new { x.NegocioId, x.Telefono }).IsUnique();
            e.HasOne(x => x.Negocio).WithMany().HasForeignKey(x => x.NegocioId).OnDelete(DeleteBehavior.Cascade);

            // 10 jugadores de prueba del club (inventados), todos con consentimiento.
            e.HasData(DatosPruebaPadel.Jugadores().Select(j => new Contacto
            {
                Id = j.Id, NegocioId = ClubId, Telefono = j.Telefono, Nombre = j.Nombre,
                AceptaAvisos = true, AceptaAvisosEn = DatosPruebaPadel.FechaConsentimiento, CreadoEn = FechaSemilla
            }).Concat(
            // 10 clientes de prueba del taller (inventados), todos con consentimiento.
            DatosPruebaTaller.Clientes().Select(c => new Contacto
            {
                Id = c.Id, NegocioId = TallerId, Telefono = c.Telefono, Nombre = c.Nombre,
                AceptaAvisos = true, AceptaAvisosEn = DatosPruebaTaller.FechaConsentimiento, CreadoEn = FechaSemilla
            })));
        });

        mb.Entity<Mensaje>(e =>
        {
            e.ToTable("mensajes", t => t.HasCheckConstraint("ck_mensajes_rol", "rol in ('cliente', 'staff', 'bot', 'persona')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.Contenido).HasColumnType("jsonb");
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.HasIndex(x => x.WaMessageId).IsUnique();
            e.HasIndex(x => new { x.NegocioId, x.Telefono, x.CreadoEn }, "mensajes_conversacion")
                .IsDescending(false, false, true);
            e.HasIndex(x => x.CreadoEn, "mensajes_pendientes")
                .HasFilter("procesado_en is null and rol = 'cliente'");
            e.HasOne(x => x.Negocio).WithMany().HasForeignKey(x => x.NegocioId).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<Solicitud>(e =>
        {
            e.ToTable("solicitudes", t => t.HasCheckConstraint("ck_solicitudes_estado", "estado in ('pendiente', 'confirmada', 'rechazada', 'cancelada')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.Numero).UseIdentityAlwaysColumn();
            e.Property(x => x.Detalle).HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb");
            e.Property(x => x.Estado).HasDefaultValue("pendiente");
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.HasOne(x => x.Negocio).WithMany().HasForeignKey(x => x.NegocioId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Contacto).WithMany().HasForeignKey(x => x.ContactoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Staff>().WithMany().HasForeignKey(x => x.ResueltaPor);
        });

        mb.Entity<UsoIa>(e =>
        {
            e.ToTable("uso_ia");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.HasOne(x => x.Negocio).WithMany().HasForeignKey(x => x.NegocioId).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<Preferencia>(e =>
        {
            e.ToTable("padel_preferencias", t => t.HasCheckConstraint("ck_padel_preferencias_dia", "dia_semana between 0 and 6"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.HasIndex(x => x.ContactoId);
            e.HasOne(x => x.Contacto).WithMany().HasForeignKey(x => x.ContactoId).OnDelete(DeleteBehavior.Cascade);

            e.HasData(DatosPruebaPadel.Franjas.Select((f, i) => new Preferencia
            {
                Id = Guid.Parse($"11111111-1111-1111-cccc-{i + 1:D12}"), ContactoId = DatosPruebaPadel.IdJugador(f.Jugador),
                DiaSemana = f.Dia, HoraDesde = TimeOnly.Parse(f.Desde), HoraHasta = TimeOnly.Parse(f.Hasta)
            }));
        });

        mb.Entity<TurnoLiberado>(e =>
        {
            e.ToTable("padel_turnos_liberados", t => t.HasCheckConstraint("ck_padel_turnos_liberados_estado",
                "estado in ('borrador', 'ofrecido', 'tomado', 'vencido', 'cancelado')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.Numero).UseIdentityAlwaysColumn();
            e.Property(x => x.Estado).HasDefaultValue("borrador");
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.HasIndex(x => new { x.NegocioId, x.Estado });
            e.HasOne(x => x.Negocio).WithMany().HasForeignKey(x => x.NegocioId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Tomador).WithMany().HasForeignKey(x => x.TomadoPor);
            e.HasOne<Staff>().WithMany().HasForeignKey(x => x.CreadoPor);
        });

        mb.Entity<Oferta>(e =>
        {
            e.ToTable("padel_ofertas");
            e.HasKey(x => new { x.TurnoLiberadoId, x.ContactoId });
            e.Property(x => x.EnviadoEn).HasDefaultValueSql("now()");
            e.HasIndex(x => x.ContactoId);
            e.HasOne(x => x.TurnoLiberado).WithMany().HasForeignKey(x => x.TurnoLiberadoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Contacto).WithMany().HasForeignKey(x => x.ContactoId).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<Vehiculo>(e =>
        {
            e.ToTable("taller_vehiculos");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.IntervaloMeses).HasDefaultValue((short)6);
            e.HasIndex(x => new { x.NegocioId, x.Patente }).IsUnique();
            e.HasIndex(x => x.ContactoId);
            e.HasOne(x => x.Negocio).WithMany().HasForeignKey(x => x.NegocioId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Contacto).WithMany().HasForeignKey(x => x.ContactoId).OnDelete(DeleteBehavior.Cascade);

            e.HasData(DatosPruebaTaller.Vehiculos.Select((v, i) => new Vehiculo
            {
                Id = DatosPruebaTaller.IdVehiculo(i + 1), NegocioId = TallerId, ContactoId = DatosPruebaTaller.IdCliente(v.Cliente),
                Patente = v.Patente, Marca = v.Marca, Modelo = v.Modelo, Anio = v.Anio, Km = v.Km,
                UltimoService = v.UltimoService, IntervaloMeses = v.Intervalo
            }));
        });

        mb.Entity<Orden>(e =>
        {
            e.ToTable("taller_ordenes", t => t.HasCheckConstraint("ck_taller_ordenes_estado",
                "estado in ('recibido', 'en_diagnostico', 'esperando_repuesto', 'en_reparacion', 'listo', 'entregado')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.Estado).HasDefaultValue("recibido");
            e.Property(x => x.Abierta).HasDefaultValue(true);
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.Property(x => x.ActualizadoEn).HasDefaultValueSql("now()");
            e.HasIndex(x => x.VehiculoId).IsUnique().HasFilter("abierta").HasDatabaseName("una_orden_abierta");
            e.HasIndex(x => x.NegocioId);
            e.HasOne(x => x.Negocio).WithMany().HasForeignKey(x => x.NegocioId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Vehiculo).WithMany().HasForeignKey(x => x.VehiculoId).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<Diagnostico>(e =>
        {
            e.ToTable("taller_diagnosticos", t => t.HasCheckConstraint("ck_taller_diagnosticos_urgencia",
                "urgencia in ('alta', 'media', 'baja')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.CausasPosibles).HasColumnType("jsonb");
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.HasIndex(x => new { x.NegocioId, x.CreadoEn });
            e.HasOne(x => x.Negocio).WithMany().HasForeignKey(x => x.NegocioId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Contacto).WithMany().HasForeignKey(x => x.ContactoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Vehiculo).WithMany().HasForeignKey(x => x.VehiculoId);
        });

        // Columnas en snake_case, como en el SQL del plan (WaPhoneNumberId -> wa_phone_number_id).
        foreach (var entidad in mb.Model.GetEntityTypes())
            foreach (var propiedad in entidad.GetProperties())
                propiedad.SetColumnName(ASnakeCase(propiedad.Name));
    }

    private static string ASnakeCase(string nombre) =>
        Regex.Replace(nombre, "(?<=[a-z0-9])([A-Z])", "_$1").ToLowerInvariant();
}
