using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Asistente.Api.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Taller : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "taller_vehiculos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    negocio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contacto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patente = table.Column<string>(type: "text", nullable: false),
                    marca = table.Column<string>(type: "text", nullable: true),
                    modelo = table.Column<string>(type: "text", nullable: true),
                    anio = table.Column<short>(type: "smallint", nullable: true),
                    km = table.Column<int>(type: "integer", nullable: true),
                    ultimo_service = table.Column<DateOnly>(type: "date", nullable: true),
                    intervalo_meses = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)6),
                    ultimo_recordatorio_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_taller_vehiculos", x => x.id);
                    table.ForeignKey(
                        name: "FK_taller_vehiculos_contactos_contacto_id",
                        column: x => x.contacto_id,
                        principalTable: "contactos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_taller_vehiculos_negocios_negocio_id",
                        column: x => x.negocio_id,
                        principalTable: "negocios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "taller_diagnosticos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    negocio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contacto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehiculo_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sintomas = table.Column<string>(type: "text", nullable: false),
                    causas_posibles = table.Column<string>(type: "jsonb", nullable: false),
                    urgencia = table.Column<string>(type: "text", nullable: false),
                    resumen = table.Column<string>(type: "text", nullable: false),
                    correccion_mecanico = table.Column<string>(type: "text", nullable: true),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_taller_diagnosticos", x => x.id);
                    table.CheckConstraint("ck_taller_diagnosticos_urgencia", "urgencia in ('alta', 'media', 'baja')");
                    table.ForeignKey(
                        name: "FK_taller_diagnosticos_contactos_contacto_id",
                        column: x => x.contacto_id,
                        principalTable: "contactos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_taller_diagnosticos_negocios_negocio_id",
                        column: x => x.negocio_id,
                        principalTable: "negocios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_taller_diagnosticos_taller_vehiculos_vehiculo_id",
                        column: x => x.vehiculo_id,
                        principalTable: "taller_vehiculos",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "taller_ordenes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    negocio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehiculo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    estado = table.Column<string>(type: "text", nullable: false, defaultValue: "recibido"),
                    abierta = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    avisado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    actualizado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_taller_ordenes", x => x.id);
                    table.CheckConstraint("ck_taller_ordenes_estado", "estado in ('recibido', 'en_diagnostico', 'esperando_repuesto', 'en_reparacion', 'listo', 'entregado')");
                    table.ForeignKey(
                        name: "FK_taller_ordenes_negocios_negocio_id",
                        column: x => x.negocio_id,
                        principalTable: "negocios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_taller_ordenes_taller_vehiculos_vehiculo_id",
                        column: x => x.vehiculo_id,
                        principalTable: "taller_vehiculos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "contactos",
                columns: new[] { "id", "acepta_avisos", "acepta_avisos_en", "baja_en", "creado_en", "negocio_id", "nombre", "pausado_hasta", "telefono", "ultima_alerta_en" },
                values: new object[,]
                {
                    { new Guid("22222222-2222-2222-bbbb-000000000001"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("22222222-2222-2222-2222-222222222222"), "Cliente 01", null, "5491100020001", null },
                    { new Guid("22222222-2222-2222-bbbb-000000000002"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("22222222-2222-2222-2222-222222222222"), "Cliente 02", null, "5491100020002", null },
                    { new Guid("22222222-2222-2222-bbbb-000000000003"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("22222222-2222-2222-2222-222222222222"), "Cliente 03", null, "5491100020003", null },
                    { new Guid("22222222-2222-2222-bbbb-000000000004"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("22222222-2222-2222-2222-222222222222"), "Cliente 04", null, "5491100020004", null },
                    { new Guid("22222222-2222-2222-bbbb-000000000005"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("22222222-2222-2222-2222-222222222222"), "Cliente 05", null, "5491100020005", null },
                    { new Guid("22222222-2222-2222-bbbb-000000000006"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("22222222-2222-2222-2222-222222222222"), "Cliente 06", null, "5491100020006", null },
                    { new Guid("22222222-2222-2222-bbbb-000000000007"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("22222222-2222-2222-2222-222222222222"), "Cliente 07", null, "5491100020007", null },
                    { new Guid("22222222-2222-2222-bbbb-000000000008"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("22222222-2222-2222-2222-222222222222"), "Cliente 08", null, "5491100020008", null },
                    { new Guid("22222222-2222-2222-bbbb-000000000009"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("22222222-2222-2222-2222-222222222222"), "Cliente 09", null, "5491100020009", null },
                    { new Guid("22222222-2222-2222-bbbb-000000000010"), true, new DateTime(2026, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), new Guid("22222222-2222-2222-2222-222222222222"), "Cliente 10", null, "5491100020010", null }
                });

            migrationBuilder.UpdateData(
                table: "negocios",
                keyColumn: "id",
                keyValue: new Guid("22222222-2222-2222-2222-222222222222"),
                columns: new[] { "config", "info" },
                values: new object[] { "{\"dias_anticipacion_service\":7,\"dias_entre_recordatorios\":30,\"intervalo_service_meses_default\":6}", "{\"direccion\":\"Calle Falsa 123\",\"horario\":{\"lun-vie\":\"08:00-18:00\",\"sab\":\"08:00-13:00\"},\"servicios\":[\"Service y cambio de aceite\",\"Frenos\",\"Tren delantero\",\"Alineación y balanceo\",\"Diagnóstico con scanner\"],\"no_hacemos\":[\"Chapa y pintura\",\"Tapizados\"],\"marcas\":[\"Fiat\",\"Ford\",\"Volkswagen\",\"Chevrolet\",\"Renault\",\"Peugeot\"]}" });

            migrationBuilder.InsertData(
                table: "taller_vehiculos",
                columns: new[] { "id", "anio", "contacto_id", "intervalo_meses", "km", "marca", "modelo", "negocio_id", "patente", "ultimo_recordatorio_en", "ultimo_service" },
                values: new object[,]
                {
                    { new Guid("22222222-2222-2222-cccc-000000000001"), (short)2020, new Guid("22222222-2222-2222-bbbb-000000000001"), (short)6, 62000, "Fiat", "Cronos", new Guid("22222222-2222-2222-2222-222222222222"), "ABC123", null, new DateOnly(2026, 5, 10) },
                    { new Guid("22222222-2222-2222-cccc-000000000002"), (short)2015, new Guid("22222222-2222-2222-bbbb-000000000002"), (short)6, 118000, "Ford", "Fiesta", new Guid("22222222-2222-2222-2222-222222222222"), "ABC124", null, new DateOnly(2026, 6, 20) },
                    { new Guid("22222222-2222-2222-cccc-000000000003"), (short)2017, new Guid("22222222-2222-2222-bbbb-000000000003"), (short)6, 95000, "Volkswagen", "Gol Trend", new Guid("22222222-2222-2222-2222-222222222222"), "ABC125", null, new DateOnly(2025, 11, 5) },
                    { new Guid("22222222-2222-2222-cccc-000000000004"), (short)2021, new Guid("22222222-2222-2222-bbbb-000000000004"), (short)6, 41000, "Chevrolet", "Onix", new Guid("22222222-2222-2222-2222-222222222222"), "ABC126", null, new DateOnly(2026, 11, 15) },
                    { new Guid("22222222-2222-2222-cccc-000000000005"), (short)2018, new Guid("22222222-2222-2222-bbbb-000000000005"), (short)6, 87000, "Renault", "Sandero", new Guid("22222222-2222-2222-2222-222222222222"), "ABC127", null, new DateOnly(2026, 6, 15) },
                    { new Guid("22222222-2222-2222-cccc-000000000006"), (short)2022, new Guid("22222222-2222-2222-bbbb-000000000006"), (short)6, 28000, "Peugeot", "208", new Guid("22222222-2222-2222-2222-222222222222"), "ABC128", null, new DateOnly(2026, 10, 1) },
                    { new Guid("22222222-2222-2222-cccc-000000000007"), (short)2012, new Guid("22222222-2222-2222-bbbb-000000000007"), (short)6, 150000, "Fiat", "Palio", new Guid("22222222-2222-2222-2222-222222222222"), "ABC129", null, null },
                    { new Guid("22222222-2222-2222-cccc-000000000008"), (short)2019, new Guid("22222222-2222-2222-bbbb-000000000008"), (short)12, 99000, "Ford", "Ranger", new Guid("22222222-2222-2222-2222-222222222222"), "ABC130", null, new DateOnly(2026, 4, 1) },
                    { new Guid("22222222-2222-2222-cccc-000000000009"), (short)2021, new Guid("22222222-2222-2222-bbbb-000000000009"), (short)12, 70000, "Volkswagen", "Amarok", new Guid("22222222-2222-2222-2222-222222222222"), "ABC131", null, new DateOnly(2026, 12, 1) },
                    { new Guid("22222222-2222-2222-cccc-000000000010"), (short)2016, new Guid("22222222-2222-2222-bbbb-000000000010"), (short)6, 132000, "Chevrolet", "Cruze", new Guid("22222222-2222-2222-2222-222222222222"), "ABC132", null, new DateOnly(2026, 6, 12) },
                    { new Guid("22222222-2222-2222-cccc-000000000011"), (short)2014, new Guid("22222222-2222-2222-bbbb-000000000001"), (short)6, 140000, "Renault", "Kangoo", new Guid("22222222-2222-2222-2222-222222222222"), "ABC133", null, new DateOnly(2026, 1, 20) },
                    { new Guid("22222222-2222-2222-cccc-000000000012"), (short)2019, new Guid("22222222-2222-2222-bbbb-000000000003"), (short)6, 83000, "Peugeot", "Partner", new Guid("22222222-2222-2222-2222-222222222222"), "ABC134", null, new DateOnly(2026, 7, 8) },
                    { new Guid("22222222-2222-2222-cccc-000000000013"), (short)2022, new Guid("22222222-2222-2222-bbbb-000000000005"), (short)12, 35000, "Fiat", "Toro", new Guid("22222222-2222-2222-2222-222222222222"), "ABC135", null, new DateOnly(2026, 12, 10) },
                    { new Guid("22222222-2222-2222-cccc-000000000014"), (short)2013, new Guid("22222222-2222-2222-bbbb-000000000007"), (short)6, 160000, "Ford", "Focus", new Guid("22222222-2222-2222-2222-222222222222"), "ABC136", null, new DateOnly(2026, 3, 3) },
                    { new Guid("22222222-2222-2222-cccc-000000000015"), (short)2023, new Guid("22222222-2222-2222-bbbb-000000000010"), (short)6, 12000, "Volkswagen", "Polo", new Guid("22222222-2222-2222-2222-222222222222"), "ABC137", null, new DateOnly(2026, 9, 25) }
                });

            migrationBuilder.CreateIndex(
                name: "IX_taller_diagnosticos_contacto_id",
                table: "taller_diagnosticos",
                column: "contacto_id");

            migrationBuilder.CreateIndex(
                name: "IX_taller_diagnosticos_negocio_id_creado_en",
                table: "taller_diagnosticos",
                columns: new[] { "negocio_id", "creado_en" });

            migrationBuilder.CreateIndex(
                name: "IX_taller_diagnosticos_vehiculo_id",
                table: "taller_diagnosticos",
                column: "vehiculo_id");

            migrationBuilder.CreateIndex(
                name: "IX_taller_ordenes_negocio_id",
                table: "taller_ordenes",
                column: "negocio_id");

            migrationBuilder.CreateIndex(
                name: "una_orden_abierta",
                table: "taller_ordenes",
                column: "vehiculo_id",
                unique: true,
                filter: "abierta");

            migrationBuilder.CreateIndex(
                name: "IX_taller_vehiculos_contacto_id",
                table: "taller_vehiculos",
                column: "contacto_id");

            migrationBuilder.CreateIndex(
                name: "IX_taller_vehiculos_negocio_id_patente",
                table: "taller_vehiculos",
                columns: new[] { "negocio_id", "patente" },
                unique: true);

            // Solo la API usa la base: RLS activado y sin políticas (igual que las demás tablas).
            foreach (var tabla in new[] { "taller_vehiculos", "taller_ordenes", "taller_diagnosticos" })
                migrationBuilder.Sql($"alter table {tabla} enable row level security;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "taller_diagnosticos");

            migrationBuilder.DropTable(
                name: "taller_ordenes");

            migrationBuilder.DropTable(
                name: "taller_vehiculos");

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("22222222-2222-2222-bbbb-000000000001"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("22222222-2222-2222-bbbb-000000000002"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("22222222-2222-2222-bbbb-000000000003"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("22222222-2222-2222-bbbb-000000000004"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("22222222-2222-2222-bbbb-000000000005"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("22222222-2222-2222-bbbb-000000000006"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("22222222-2222-2222-bbbb-000000000007"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("22222222-2222-2222-bbbb-000000000008"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("22222222-2222-2222-bbbb-000000000009"));

            migrationBuilder.DeleteData(
                table: "contactos",
                keyColumn: "id",
                keyValue: new Guid("22222222-2222-2222-bbbb-000000000010"));

            migrationBuilder.UpdateData(
                table: "negocios",
                keyColumn: "id",
                keyValue: new Guid("22222222-2222-2222-2222-222222222222"),
                columns: new[] { "config", "info" },
                values: new object[] { "{}", "{}" });
        }
    }
}
