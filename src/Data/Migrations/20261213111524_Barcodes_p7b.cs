using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Ecommerce.Data.Migrations
{
    /// <inheritdoc />
    public partial class Barcodes_p7b : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BarcodeSequences",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    Prefijo = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    UltimoNumero = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BarcodeSequences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BarcodeSequences_Sucursales_SucursalId",
                        column: x => x.SucursalId,
                        principalTable: "Sucursales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BarcodeSequences_SucursalId",
                table: "BarcodeSequences",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_BarcodeSequences_SucursalId_Prefijo",
                table: "BarcodeSequences",
                columns: new[] { "SucursalId", "Prefijo" },
                unique: true);

            // RLS para BarcodeSequences
            migrationBuilder.Sql("""
                ALTER TABLE "BarcodeSequences" ENABLE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS tenant_isolation ON "BarcodeSequences";
                CREATE POLICY tenant_isolation ON "BarcodeSequences"
                  USING ("SucursalId" = NULLIF(current_setting('app.current_sucursal', true), '')::integer)
                  WITH CHECK ("SucursalId" = NULLIF(current_setting('app.current_sucursal', true), '')::integer);
                ALTER TABLE "BarcodeSequences" FORCE ROW LEVEL SECURITY;
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Revertir RLS para BarcodeSequences
            migrationBuilder.Sql("""
                DROP POLICY IF EXISTS tenant_isolation ON "BarcodeSequences";
                ALTER TABLE "BarcodeSequences" NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE "BarcodeSequences" DISABLE ROW LEVEL SECURITY;
            """);

            migrationBuilder.DropTable(
                name: "BarcodeSequences");
        }
    }
}
