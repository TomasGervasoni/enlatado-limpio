using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Ecommerce.Data.Migrations
{
    /// <inheritdoc />
    public partial class WebPushNotificaciones_p7e : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_MovimientosStock_Id_SucursalId",
                table: "MovimientosStock",
                columns: new[] { "Id", "SucursalId" });

            migrationBuilder.CreateTable(
                name: "CambiosTalle",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    Fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    VarianteDevueltaId = table.Column<int>(type: "integer", nullable: false),
                    CantidadDevuelta = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    PrecioDevuelta = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    VarianteVendidaId = table.Column<int>(type: "integer", nullable: false),
                    CantidadVendida = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    PrecioVendida = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    DiferenciaPrecio = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    MovimientoDevolucionId = table.Column<int>(type: "integer", nullable: false),
                    MovimientoVentaId = table.Column<int>(type: "integer", nullable: false),
                    Observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CambiosTalle", x => x.Id);
                    table.UniqueConstraint("AK_CambiosTalle_Id_SucursalId", x => new { x.Id, x.SucursalId });
                    table.ForeignKey(
                        name: "FK_CambiosTalle_MovimientosStock_MovimientoDevolucionId_Sucurs~",
                        columns: x => new { x.MovimientoDevolucionId, x.SucursalId },
                        principalTable: "MovimientosStock",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CambiosTalle_MovimientosStock_MovimientoVentaId_SucursalId",
                        columns: x => new { x.MovimientoVentaId, x.SucursalId },
                        principalTable: "MovimientosStock",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CambiosTalle_Sucursales_SucursalId",
                        column: x => x.SucursalId,
                        principalTable: "Sucursales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CambiosTalle_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CambiosTalle_Variantes_VarianteDevueltaId",
                        column: x => x.VarianteDevueltaId,
                        principalTable: "Variantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CambiosTalle_Variantes_VarianteVendidaId",
                        column: x => x.VarianteVendidaId,
                        principalTable: "Variantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ConteosFisicos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    FechaApertura = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaCierre = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    StockSnapshotJson = table.Column<string>(type: "jsonb", nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConteosFisicos", x => x.Id);
                    table.UniqueConstraint("AK_ConteosFisicos_Id_SucursalId", x => new { x.Id, x.SucursalId });
                    table.ForeignKey(
                        name: "FK_ConteosFisicos_Sucursales_SucursalId",
                        column: x => x.SucursalId,
                        principalTable: "Sucursales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConteosFisicos_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SuscripcionesPush",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    Endpoint = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    P256dh = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Auth = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SuscripcionesPush", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SuscripcionesPush_Sucursales_SucursalId",
                        column: x => x.SucursalId,
                        principalTable: "Sucursales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SuscripcionesPush_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ConteoFisicoItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    ConteoFisicoId = table.Column<int>(type: "integer", nullable: false),
                    ProductoId = table.Column<int>(type: "integer", nullable: false),
                    VarianteId = table.Column<int>(type: "integer", nullable: true),
                    CantidadContada = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    StockSistema = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConteoFisicoItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConteoFisicoItems_ConteosFisicos_ConteoFisicoId_SucursalId",
                        columns: x => new { x.ConteoFisicoId, x.SucursalId },
                        principalTable: "ConteosFisicos",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ConteoFisicoItems_Productos_ProductoId_SucursalId",
                        columns: x => new { x.ProductoId, x.SucursalId },
                        principalTable: "Productos",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConteoFisicoItems_Variantes_VarianteId",
                        column: x => x.VarianteId,
                        principalTable: "Variantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CambiosTalle_MovimientoDevolucionId_SucursalId",
                table: "CambiosTalle",
                columns: new[] { "MovimientoDevolucionId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_CambiosTalle_MovimientoVentaId_SucursalId",
                table: "CambiosTalle",
                columns: new[] { "MovimientoVentaId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_CambiosTalle_SucursalId",
                table: "CambiosTalle",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_CambiosTalle_SucursalId_Fecha",
                table: "CambiosTalle",
                columns: new[] { "SucursalId", "Fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_CambiosTalle_UsuarioId",
                table: "CambiosTalle",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_CambiosTalle_VarianteDevueltaId",
                table: "CambiosTalle",
                column: "VarianteDevueltaId");

            migrationBuilder.CreateIndex(
                name: "IX_CambiosTalle_VarianteVendidaId",
                table: "CambiosTalle",
                column: "VarianteVendidaId");

            migrationBuilder.CreateIndex(
                name: "IX_ConteoFisicoItems_ConteoFisicoId_ProductoId_VarianteId",
                table: "ConteoFisicoItems",
                columns: new[] { "ConteoFisicoId", "ProductoId", "VarianteId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConteoFisicoItems_ConteoFisicoId_SucursalId",
                table: "ConteoFisicoItems",
                columns: new[] { "ConteoFisicoId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_ConteoFisicoItems_ProductoId_SucursalId",
                table: "ConteoFisicoItems",
                columns: new[] { "ProductoId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_ConteoFisicoItems_SucursalId",
                table: "ConteoFisicoItems",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_ConteoFisicoItems_SucursalId_ConteoFisicoId",
                table: "ConteoFisicoItems",
                columns: new[] { "SucursalId", "ConteoFisicoId" });

            migrationBuilder.CreateIndex(
                name: "IX_ConteoFisicoItems_VarianteId",
                table: "ConteoFisicoItems",
                column: "VarianteId");

            migrationBuilder.CreateIndex(
                name: "IX_ConteosFisicos_SucursalId",
                table: "ConteosFisicos",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_ConteosFisicos_SucursalId_Estado",
                table: "ConteosFisicos",
                columns: new[] { "SucursalId", "Estado" });

            migrationBuilder.CreateIndex(
                name: "IX_ConteosFisicos_SucursalId_FechaApertura",
                table: "ConteosFisicos",
                columns: new[] { "SucursalId", "FechaApertura" });

            migrationBuilder.CreateIndex(
                name: "IX_ConteosFisicos_UsuarioId",
                table: "ConteosFisicos",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_SuscripcionesPush_Endpoint",
                table: "SuscripcionesPush",
                column: "Endpoint",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SuscripcionesPush_SucursalId",
                table: "SuscripcionesPush",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_SuscripcionesPush_SucursalId_UsuarioId",
                table: "SuscripcionesPush",
                columns: new[] { "SucursalId", "UsuarioId" });

            migrationBuilder.CreateIndex(
                name: "IX_SuscripcionesPush_UsuarioId",
                table: "SuscripcionesPush",
                column: "UsuarioId");

            // RLS para SuscripcionesPush (tenant isolation + FORCE)
            migrationBuilder.Sql(@"
                ALTER TABLE ""SuscripcionesPush"" ENABLE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON ""SuscripcionesPush""
                    USING (""SucursalId"" = current_setting('app.current_sucursal', true)::int);
                ALTER TABLE ""SuscripcionesPush"" FORCE ROW LEVEL SECURITY;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Quitar RLS antes de dropear la tabla
            migrationBuilder.Sql(@"
                ALTER TABLE ""SuscripcionesPush"" DROP POLICY IF EXISTS tenant_isolation;
                ALTER TABLE ""SuscripcionesPush"" NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE ""SuscripcionesPush"" DISABLE ROW LEVEL SECURITY;
            ");

            migrationBuilder.DropTable(
                name: "CambiosTalle");

            migrationBuilder.DropTable(
                name: "ConteoFisicoItems");

            migrationBuilder.DropTable(
                name: "SuscripcionesPush");

            migrationBuilder.DropTable(
                name: "ConteosFisicos");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_MovimientosStock_Id_SucursalId",
                table: "MovimientosStock");
        }
    }
}
