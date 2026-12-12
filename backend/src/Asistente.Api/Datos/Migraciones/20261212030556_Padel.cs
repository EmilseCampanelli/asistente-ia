using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Asistente.Api.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Padel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "padel_preferencias",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    contacto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dia_semana = table.Column<short>(type: "smallint", nullable: false),
                    hora_desde = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    hora_hasta = table.Column<TimeOnly>(type: "time without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_padel_preferencias", x => x.id);
                    table.CheckConstraint("ck_padel_preferencias_dia", "dia_semana between 0 and 6");
                    table.ForeignKey(
                        name: "FK_padel_preferencias_contactos_contacto_id",
                        column: x => x.contacto_id,
                        principalTable: "contactos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "padel_turnos_liberados",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    numero = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    negocio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cancha = table.Column<string>(type: "text", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    hora = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    estado = table.Column<string>(type: "text", nullable: false, defaultValue: "borrador"),
                    tomado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    vence_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_padel_turnos_liberados", x => x.id);
                    table.CheckConstraint("ck_padel_turnos_liberados_estado", "estado in ('borrador', 'ofrecido', 'tomado', 'vencido', 'cancelado')");
                    table.ForeignKey(
                        name: "FK_padel_turnos_liberados_contactos_tomado_por",
                        column: x => x.tomado_por,
                        principalTable: "contactos",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "FK_padel_turnos_liberados_negocios_negocio_id",
                        column: x => x.negocio_id,
                        principalTable: "negocios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_padel_turnos_liberados_staff_creado_por",
                        column: x => x.creado_por,
                        principalTable: "staff",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "padel_ofertas",
                columns: table => new
                {
                    turno_liberado_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contacto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enviado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_padel_ofertas", x => new { x.turno_liberado_id, x.contacto_id });
                    table.ForeignKey(
                        name: "FK_padel_ofertas_contactos_contacto_id",
                        column: x => x.contacto_id,
                        principalTable: "contactos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_padel_ofertas_padel_turnos_liberados_turno_liberado_id",
                        column: x => x.turno_liberado_id,
                        principalTable: "padel_turnos_liberados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "contactos",
                columns: new[] { "id", "acepta_avisos", "acepta_avisos_en", "baja_en", "creado_en", "negocio_id", "nombre", "pausado_hasta", "telefono", "ultima_alerta_en" },
                values: new object[,]
                {
                    { new Guid("11111111-1111-1111-bbbb-000000000001"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("11111111-1111-1111-1111-111111111111"), "Jugador Uno", null, "5491100010001", null },
                    { new Guid("11111111-1111-1111-bbbb-000000000002"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("11111111-1111-1111-1111-111111111111"), "Jugador Dos", null, "5491100010002", null },
                    { new Guid("11111111-1111-1111-bbbb-000000000003"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("11111111-1111-1111-1111-111111111111"), "Jugador Tres", null, "5491100010003", null },
                    { new Guid("11111111-1111-1111-bbbb-000000000004"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("11111111-1111-1111-1111-111111111111"), "Jugador Cuatro", null, "5491100010004", null },
                    { new Guid("11111111-1111-1111-bbbb-000000000005"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("11111111-1111-1111-1111-111111111111"), "Jugador Cinco", null, "5491100010005", null },
                    { new Guid("11111111-1111-1111-bbbb-000000000006"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("11111111-1111-1111-1111-111111111111"), "Jugador Seis", null, "5491100010006", null },
                    { new Guid("11111111-1111-1111-bbbb-000000000007"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("11111111-1111-1111-1111-111111111111"), "Jugador Siete", null, "5491100010007", null },
                    { new Guid("11111111-1111-1111-bbbb-000000000008"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("11111111-1111-1111-1111-111111111111"), "Jugador Ocho", null, "5491100010008", null },
                    { new Guid("11111111-1111-1111-bbbb-000000000009"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("11111111-1111-1111-1111-111111111111"), "Jugador Nueve", null, "5491100010009", null },
                    { new Guid("11111111-1111-1111-bbbb-000000000010"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("11111111-1111-1111-1111-111111111111"), "Jugador Diez", null, "5491100010010", null }
                });

            migrationBuilder.UpdateData(
                table: "negocios",
                keyColumn: "id",
                keyValue: new Guid("11111111-1111-1111-1111-111111111111"),
                columns: new[] { "config", "info" },
                values: new object[] { "{\"max_avisos_por_turno\":20,\"max_avisos_por_dia_por_jugador\":1,\"vence_min_antes\":60}", "{\"direccion\":\"Av. Siempreviva 742\",\"horario\":{\"lun-vie\":\"08:00-24:00\",\"sab-dom\":\"09:00-23:00\"},\"duracion_turno_min\":90,\"canchas\":[\"Cancha 1\",\"Cancha 2\",\"Cancha 3\",\"Cancha 4\"],\"precios\":[{\"franja\":\"lun-vie hasta 17\",\"precio\":28000},{\"franja\":\"pico\",\"precio\":40000}],\"clases\":\"Clases grupales martes y jueves 19 h. Consultar por particulares.\",\"otros\":\"Alquiler de paletas $3.000. Vestuarios con ducha.\"}" });

            migrationBuilder.InsertData(
                table: "padel_preferencias",
                columns: new[] { "id", "contacto_id", "dia_semana", "hora_desde", "hora_hasta" },
                values: new object[,]
                {
                    { new Guid("11111111-1111-1111-cccc-000000000001"), new Guid("11111111-1111-1111-bbbb-000000000001"), (short)1, new TimeOnly(19, 0, 0), new TimeOnly(22, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000002"), new Guid("11111111-1111-1111-bbbb-000000000001"), (short)3, new TimeOnly(19, 0, 0), new TimeOnly(22, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000003"), new Guid("11111111-1111-1111-bbbb-000000000002"), (short)1, new TimeOnly(18, 0, 0), new TimeOnly(21, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000004"), new Guid("11111111-1111-1111-bbbb-000000000002"), (short)5, new TimeOnly(20, 0, 0), new TimeOnly(23, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000005"), new Guid("11111111-1111-1111-bbbb-000000000003"), (short)2, new TimeOnly(19, 0, 0), new TimeOnly(23, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000006"), new Guid("11111111-1111-1111-bbbb-000000000004"), (short)2, new TimeOnly(8, 0, 0), new TimeOnly(11, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000007"), new Guid("11111111-1111-1111-bbbb-000000000004"), (short)4, new TimeOnly(8, 0, 0), new TimeOnly(11, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000008"), new Guid("11111111-1111-1111-bbbb-000000000005"), (short)3, new TimeOnly(20, 0, 0), new TimeOnly(23, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000009"), new Guid("11111111-1111-1111-bbbb-000000000005"), (short)1, new TimeOnly(19, 0, 0), new TimeOnly(21, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000010"), new Guid("11111111-1111-1111-bbbb-000000000006"), (short)6, new TimeOnly(10, 0, 0), new TimeOnly(14, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000011"), new Guid("11111111-1111-1111-bbbb-000000000006"), (short)0, new TimeOnly(10, 0, 0), new TimeOnly(14, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000012"), new Guid("11111111-1111-1111-bbbb-000000000007"), (short)4, new TimeOnly(19, 0, 0), new TimeOnly(22, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000013"), new Guid("11111111-1111-1111-bbbb-000000000008"), (short)5, new TimeOnly(18, 0, 0), new TimeOnly(22, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000014"), new Guid("11111111-1111-1111-bbbb-000000000008"), (short)6, new TimeOnly(16, 0, 0), new TimeOnly(20, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000015"), new Guid("11111111-1111-1111-bbbb-000000000009"), (short)0, new TimeOnly(17, 0, 0), new TimeOnly(21, 0, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000016"), new Guid("11111111-1111-1111-bbbb-000000000010"), (short)3, new TimeOnly(19, 0, 0), new TimeOnly(21, 30, 0) },
                    { new Guid("11111111-1111-1111-cccc-000000000017"), new Guid("11111111-1111-1111-bbbb-000000000010"), (short)1, new TimeOnly(20, 0, 0), new TimeOnly(23, 0, 0) }
                });

            migrationBuilder.CreateIndex(
                name: "IX_padel_ofertas_contacto_id",
                table: "padel_ofertas",
                column: "contacto_id");

            migrationBuilder.CreateIndex(
                name: "IX_padel_preferencias_contacto_id",
                table: "padel_preferencias",
                column: "contacto_id");

            migrationBuilder.CreateIndex(
                name: "IX_padel_turnos_liberados_creado_por",
                table: "padel_turnos_liberados",
                column: "creado_por");

            migrationBuilder.CreateIndex(
                name: "IX_padel_turnos_liberados_negocio_id_estado",
                table: "padel_turnos_liberados",
                columns: new[] { "negocio_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "IX_padel_turnos_liberados_tomado_por",
                table: "padel_turnos_liberados",
                column: "tomado_por");

            // Solo la API usa la base: RLS activado y sin políticas (igual que las tablas del núcleo).
            foreach (var tabla in new[] { "padel_preferencias", "padel_turnos_liberados", "padel_ofertas" })
                migrationBuilder.Sql($"alter table {tabla} enable row level security;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "padel_ofertas");

            migrationBuilder.DropTable(
                name: "padel_preferencias");

            migrationBuilder.DropTable(
                name: "padel_turnos_liberados");

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("11111111-1111-1111-bbbb-000000000001"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("11111111-1111-1111-bbbb-000000000002"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("11111111-1111-1111-bbbb-000000000003"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("11111111-1111-1111-bbbb-000000000004"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("11111111-1111-1111-bbbb-000000000005"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("11111111-1111-1111-bbbb-000000000006"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("11111111-1111-1111-bbbb-000000000007"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("11111111-1111-1111-bbbb-000000000008"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("11111111-1111-1111-bbbb-000000000009"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("11111111-1111-1111-bbbb-000000000010"));

            migrationBuilder.UpdateData(
                table: "negocios",
                keyColumn: "id",
                keyValue: new Guid("11111111-1111-1111-1111-111111111111"),
                columns: new[] { "config", "info" },
                values: new object[] { "{}", "{}" });
        }
    }
}
