using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Ecommerce.Data.Migrations
{
    /// <inheritdoc />
    public partial class StockModeloSolido_p7a : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MovimientosStock_Variantes_VarianteId",
                table: "MovimientosStock");

            migrationBuilder.RenameColumn(
                name: "Fecha",
                table: "MovimientosStock",
                newName: "FechaUtc");

            migrationBuilder.RenameIndex(
                name: "IX_MovimientosStock_SucursalId_Fecha",
                table: "MovimientosStock",
                newName: "IX_MovimientosStock_SucursalId_FechaUtc");

            migrationBuilder.AddColumn<string>(
                name: "CodigoBarras",
                table: "Variantes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Color",
                table: "Variantes",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Talle",
                table: "Variantes",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Motivo",
                table: "MovimientosStock",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "StockResultante",
                table: "MovimientosStock",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "Alertas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    Tipo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Mensaje = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    FechaUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Leida = table.Column<bool>(type: "boolean", nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alertas", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Variantes_ProductoId_Talle_Color",
                table: "Variantes",
                columns: new[] { "ProductoId", "Talle", "Color" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_SucursalId_ProductoId_VarianteId",
                table: "MovimientosStock",
                columns: new[] { "SucursalId", "ProductoId", "VarianteId" });

            migrationBuilder.CreateIndex(
                name: "IX_Alertas_SucursalId",
                table: "Alertas",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_Alertas_SucursalId_FechaUtc",
                table: "Alertas",
                columns: new[] { "SucursalId", "FechaUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Alertas_SucursalId_Leida",
                table: "Alertas",
                columns: new[] { "SucursalId", "Leida" });

            migrationBuilder.AddForeignKey(
                name: "FK_MovimientosStock_Variantes_VarianteId",
                table: "MovimientosStock",
                column: "VarianteId",
                principalTable: "Variantes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Índice único filtrado para CodigoBarras por sucursal (via Producto)
            // Solo aplica cuando CodigoBarras IS NOT NULL
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_Variantes_CodigoBarras_Sucursal_Unique"
                ON "Variantes" ("CodigoBarras", "ProductoId")
                INCLUDE ("ProductoId")
                WHERE "CodigoBarras" IS NOT NULL;
                -- Nota: La unicidad real por sucursal se valida en la app consultando Producto.SucursalId
                -- Un índice parcial real con join a Productos requeriría un trigger o vista materializada.
                -- Para mantener simplicidad, usamos índice único en (CodigoBarras, ProductoId) donde CodigoBarras no es null.
                -- La app valida que no haya duplicados en la misma sucursal antes de insertar.
            """);

            // RLS para Alertas
            migrationBuilder.Sql("""
                ALTER TABLE "Alertas" ENABLE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS tenant_isolation ON "Alertas";
                CREATE POLICY tenant_isolation ON "Alertas"
                  USING ("SucursalId" = NULLIF(current_setting('app.current_sucursal', true), '')::integer)
                  WITH CHECK ("SucursalId" = NULLIF(current_setting('app.current_sucursal', true), '')::integer);
                ALTER TABLE "Alertas" FORCE ROW LEVEL SECURITY;
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Revertir RLS para Alertas
            migrationBuilder.Sql("""
                DROP POLICY IF EXISTS tenant_isolation ON "Alertas";
                ALTER TABLE "Alertas" NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE "Alertas" DISABLE ROW LEVEL SECURITY;
            """);

            // Revertir índice filtrado CodigoBarras
            migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Variantes_CodigoBarras_Sucursal_Unique\";");

            migrationBuilder.DropForeignKey(
                name: "FK_MovimientosStock_Variantes_VarianteId",
                table: "MovimientosStock");

            migrationBuilder.DropTable(
                name: "Alertas");

            migrationBuilder.DropIndex(
                name: "IX_Variantes_ProductoId_Talle_Color",
                table: "Variantes");

            migrationBuilder.DropIndex(
                name: "IX_MovimientosStock_SucursalId_ProductoId_VarianteId",
                table: "MovimientosStock");

            migrationBuilder.DropColumn(
                name: "CodigoBarras",
                table: "Variantes");

            migrationBuilder.DropColumn(
                name: "Color",
                table: "Variantes");

            migrationBuilder.DropColumn(
                name: "Talle",
                table: "Variantes");

            migrationBuilder.DropColumn(
                name: "Motivo",
                table: "MovimientosStock");

            migrationBuilder.DropColumn(
                name: "StockResultante",
                table: "MovimientosStock");

            migrationBuilder.RenameColumn(
                name: "FechaUtc",
                table: "MovimientosStock",
                newName: "Fecha");

            migrationBuilder.RenameIndex(
                name: "IX_MovimientosStock_SucursalId_FechaUtc",
                table: "MovimientosStock",
                newName: "IX_MovimientosStock_SucursalId_Fecha");

            migrationBuilder.AddForeignKey(
                name: "FK_MovimientosStock_Variantes_VarianteId",
                table: "MovimientosStock",
                column: "VarianteId",
                principalTable: "Variantes",
                principalColumn: "Id");
        }
    }
}
