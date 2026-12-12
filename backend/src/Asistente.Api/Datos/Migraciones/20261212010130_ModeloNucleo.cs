using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Asistente.Api.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class ModeloNucleo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "negocios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    nombre = table.Column<string>(type: "text", nullable: false),
                    tipo = table.Column<string>(type: "text", nullable: false),
                    wa_phone_number_id = table.Column<string>(type: "text", nullable: false),
                    zona_horaria = table.Column<string>(type: "text", nullable: false, defaultValue: "America/Argentina/Buenos_Aires"),
                    info = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    config = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    activo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_negocios", x => x.id);
                    table.CheckConstraint("ck_negocios_tipo", "tipo in ('padel', 'taller')");
                });

            migrationBuilder.CreateTable(
                name: "contactos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    negocio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    telefono = table.Column<string>(type: "text", nullable: false),
                    nombre = table.Column<string>(type: "text", nullable: true),
                    acepta_avisos = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    acepta_avisos_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    baja_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    pausado_hasta = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ultima_alerta_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contactos", x => x.id);
                    table.ForeignKey(
                        name: "FK_contactos_negocios_negocio_id",
                        column: x => x.negocio_id,
                        principalTable: "negocios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mensajes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    negocio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    telefono = table.Column<string>(type: "text", nullable: false),
                    rol = table.Column<string>(type: "text", nullable: false),
                    wa_message_id = table.Column<string>(type: "text", nullable: true),
                    tipo = table.Column<string>(type: "text", nullable: false),
                    contenido = table.Column<string>(type: "jsonb", nullable: false),
                    procesado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "text", nullable: true),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mensajes", x => x.id);
                    table.CheckConstraint("ck_mensajes_rol", "rol in ('cliente', 'staff', 'bot', 'persona')");
                    table.ForeignKey(
                        name: "FK_mensajes_negocios_negocio_id",
                        column: x => x.negocio_id,
                        principalTable: "negocios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "staff",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    negocio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "text", nullable: false),
                    telefono = table.Column<string>(type: "text", nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rol = table.Column<string>(type: "text", nullable: false, defaultValue: "staff"),
                    recibe_alertas = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_staff", x => x.id);
                    table.CheckConstraint("ck_staff_rol", "rol in ('dueno', 'staff')");
                    table.ForeignKey(
                        name: "FK_staff_negocios_negocio_id",
                        column: x => x.negocio_id,
                        principalTable: "negocios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "uso_ia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    negocio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proveedor = table.Column<string>(type: "text", nullable: false),
                    modelo = table.Column<string>(type: "text", nullable: false),
                    tokens_entrada = table.Column<int>(type: "integer", nullable: false),
                    tokens_salida = table.Column<int>(type: "integer", nullable: false),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_uso_ia", x => x.id);
                    table.ForeignKey(
                        name: "FK_uso_ia_negocios_negocio_id",
                        column: x => x.negocio_id,
                        principalTable: "negocios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "solicitudes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    numero = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    negocio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contacto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: true),
                    hora = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    detalle = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    estado = table.Column<string>(type: "text", nullable: false, defaultValue: "pendiente"),
                    respuesta_staff = table.Column<string>(type: "text", nullable: true),
                    resuelta_por = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    resuelto_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_solicitudes", x => x.id);
                    table.CheckConstraint("ck_solicitudes_estado", "estado in ('pendiente', 'confirmada', 'rechazada', 'cancelada')");
                    table.ForeignKey(
                        name: "FK_solicitudes_contactos_contacto_id",
                        column: x => x.contacto_id,
                        principalTable: "contactos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_solicitudes_negocios_negocio_id",
                        column: x => x.negocio_id,
                        principalTable: "negocios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_solicitudes_staff_resuelta_por",
                        column: x => x.resuelta_por,
                        principalTable: "staff",
                        principalColumn: "id");
                });

            migrationBuilder.InsertData(
                table: "negocios",
                columns: new[] { "id", "activo", "config", "creado_en", "info", "nombre", "tipo", "wa_phone_number_id", "zona_horaria" },
                values: new object[,]
                {
                    { new Guid("11111111-1111-1111-1111-111111111111"), true, "{}", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "{}", "Club de Prueba", "padel", "100000000000001", "America/Argentina/Buenos_Aires" },
                    { new Guid("22222222-2222-2222-2222-222222222222"), true, "{}", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "{}", "Taller de Prueba", "taller", "100000000000002", "America/Argentina/Buenos_Aires" }
                });

            migrationBuilder.InsertData(
                table: "staff",
                columns: new[] { "id", "negocio_id", "nombre", "recibe_alertas", "rol", "telefono", "usuario_id" },
                values: new object[,]
                {
                    { new Guid("11111111-1111-1111-1111-aaaaaaaaaaaa"), new Guid("11111111-1111-1111-1111-111111111111"), "Staff Club Prueba", true, "dueno", "5491100000001", null },
                    { new Guid("22222222-2222-2222-2222-aaaaaaaaaaaa"), new Guid("22222222-2222-2222-2222-222222222222"), "Staff Taller Prueba", true, "dueno", "5491100000002", null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_contactos_negocio_id_telefono",
                table: "contactos",
                columns: new[] { "negocio_id", "telefono" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_mensajes_wa_message_id",
                table: "mensajes",
                column: "wa_message_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "mensajes_conversacion",
                table: "mensajes",
                columns: new[] { "negocio_id", "telefono", "creado_en" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "mensajes_pendientes",
                table: "mensajes",
                column: "creado_en",
                filter: "procesado_en is null and rol = 'cliente'");

            migrationBuilder.CreateIndex(
                name: "IX_negocios_wa_phone_number_id",
                table: "negocios",
                column: "wa_phone_number_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_solicitudes_contacto_id",
                table: "solicitudes",
                column: "contacto_id");

            migrationBuilder.CreateIndex(
                name: "IX_solicitudes_negocio_id",
                table: "solicitudes",
                column: "negocio_id");

            migrationBuilder.CreateIndex(
                name: "IX_solicitudes_resuelta_por",
                table: "solicitudes",
                column: "resuelta_por");

            migrationBuilder.CreateIndex(
                name: "IX_staff_negocio_id_telefono",
                table: "staff",
                columns: new[] { "negocio_id", "telefono" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_staff_usuario_id",
                table: "staff",
                column: "usuario_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_uso_ia_negocio_id",
                table: "uso_ia",
                column: "negocio_id");

            // Solo la API usa la base: RLS activado y sin políticas, para que las claves públicas de Supabase no lean nada.
            foreach (var tabla in new[] { "negocios", "staff", "contactos", "mensajes", "solicitudes", "uso_ia" })
                migrationBuilder.Sql($"alter table {tabla} enable row level security;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mensajes");

            migrationBuilder.DropTable(
                name: "solicitudes");

            migrationBuilder.DropTable(
                name: "uso_ia");

            migrationBuilder.DropTable(
                name: "contactos");

            migrationBuilder.DropTable(
                name: "staff");

            migrationBuilder.DropTable(
                name: "negocios");
        }
    }
}
