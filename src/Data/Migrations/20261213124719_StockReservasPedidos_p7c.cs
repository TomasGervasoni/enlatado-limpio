using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Ecommerce.Data.Migrations
{
    /// <inheritdoc />
    public partial class StockReservasPedidos_p7c : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Pedidos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    ClienteId = table.Column<int>(type: "integer", nullable: true),
                    Estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ItemsJson = table.Column<string>(type: "jsonb", nullable: false),
                    ReservaStockIds = table.Column<List<int>>(type: "integer[]", nullable: false),
                    PagoId = table.Column<int>(type: "integer", nullable: true),
                    Observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pedidos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Pedidos_Clientes_ClienteId_SucursalId",
                        columns: x => new { x.ClienteId, x.SucursalId },
                        principalTable: "Clientes",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Pedidos_Pagos_PagoId",
                        column: x => x.PagoId,
                        principalTable: "Pagos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ReservasStock",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    ProductoId = table.Column<int>(type: "integer", nullable: false),
                    VarianteId = table.Column<int>(type: "integer", nullable: true),
                    Cantidad = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    VenceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PedidoId = table.Column<int>(type: "integer", nullable: true),
                    MovimientoStockId = table.Column<int>(type: "integer", nullable: true),
                    ReferenciaPago = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReservasStock", x => x.Id);
                    table.CheckConstraint("CK_ReservaStock_Cantidad_Positiva", "\"Cantidad\" > 0");
                    table.ForeignKey(
                        name: "FK_ReservasStock_MovimientosStock_MovimientoStockId",
                        column: x => x.MovimientoStockId,
                        principalTable: "MovimientosStock",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ReservasStock_Pedidos_PedidoId",
                        column: x => x.PedidoId,
                        principalTable: "Pedidos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ReservasStock_Productos_ProductoId_SucursalId",
                        columns: x => new { x.ProductoId, x.SucursalId },
                        principalTable: "Productos",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReservasStock_Variantes_VarianteId",
                        column: x => x.VarianteId,
                        principalTable: "Variantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_ClienteId_SucursalId",
                table: "Pedidos",
                columns: new[] { "ClienteId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_PagoId",
                table: "Pedidos",
                column: "PagoId");

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_SucursalId",
                table: "Pedidos",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_SucursalId_Creado",
                table: "Pedidos",
                columns: new[] { "SucursalId", "Creado" });

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_SucursalId_Estado",
                table: "Pedidos",
                columns: new[] { "SucursalId", "Estado" });

            migrationBuilder.CreateIndex(
                name: "IX_ReservasStock_MovimientoStockId",
                table: "ReservasStock",
                column: "MovimientoStockId");

            migrationBuilder.CreateIndex(
                name: "IX_ReservasStock_PedidoId",
                table: "ReservasStock",
                column: "PedidoId");

            migrationBuilder.CreateIndex(
                name: "IX_ReservasStock_ProductoId_SucursalId",
                table: "ReservasStock",
                columns: new[] { "ProductoId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReservasStock_ReferenciaPago",
                table: "ReservasStock",
                column: "ReferenciaPago",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReservasStock_SucursalId",
                table: "ReservasStock",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_ReservasStock_SucursalId_Estado",
                table: "ReservasStock",
                columns: new[] { "SucursalId", "Estado" });

            migrationBuilder.CreateIndex(
                name: "IX_ReservasStock_SucursalId_ProductoId_VarianteId",
                table: "ReservasStock",
                columns: new[] { "SucursalId", "ProductoId", "VarianteId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReservasStock_SucursalId_VenceUtc",
                table: "ReservasStock",
                columns: new[] { "SucursalId", "VenceUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ReservasStock_VarianteId",
                table: "ReservasStock",
                column: "VarianteId");

            // RLS para Pedidos
            migrationBuilder.Sql("""
                ALTER TABLE "Pedidos" ENABLE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS tenant_isolation ON "Pedidos";
                CREATE POLICY tenant_isolation ON "Pedidos"
                  USING ("SucursalId" = NULLIF(current_setting('app.current_sucursal', true), '')::integer)
                  WITH CHECK ("SucursalId" = NULLIF(current_setting('app.current_sucursal', true), '')::integer);
                ALTER TABLE "Pedidos" FORCE ROW LEVEL SECURITY;
            """);

            // RLS para ReservasStock
            migrationBuilder.Sql("""
                ALTER TABLE "ReservasStock" ENABLE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS tenant_isolation ON "ReservasStock";
                CREATE POLICY tenant_isolation ON "ReservasStock"
                  USING ("SucursalId" = NULLIF(current_setting('app.current_sucursal', true), '')::integer)
                  WITH CHECK ("SucursalId" = NULLIF(current_setting('app.current_sucursal', true), '')::integer);
                ALTER TABLE "ReservasStock" FORCE ROW LEVEL SECURITY;
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Revertir RLS para ReservasStock
            migrationBuilder.Sql("""
                DROP POLICY IF EXISTS tenant_isolation ON "ReservasStock";
                ALTER TABLE "ReservasStock" NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE "ReservasStock" DISABLE ROW LEVEL SECURITY;
            """);

            // Revertir RLS para Pedidos
            migrationBuilder.Sql("""
                DROP POLICY IF EXISTS tenant_isolation ON "Pedidos";
                ALTER TABLE "Pedidos" NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE "Pedidos" DISABLE ROW LEVEL SECURITY;
            """);

            migrationBuilder.DropTable(
                name: "ReservasStock");

            migrationBuilder.DropTable(
                name: "Pedidos");
        }
    }
}
