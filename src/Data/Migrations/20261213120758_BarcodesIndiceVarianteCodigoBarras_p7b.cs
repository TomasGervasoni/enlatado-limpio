using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ecommerce.Data.Migrations
{
    /// <inheritdoc />
    public partial class BarcodesIndiceVarianteCodigoBarras_p7b : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Variantes_CodigoBarras",
                table: "Variantes",
                column: "CodigoBarras",
                filter: "\"CodigoBarras\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Variantes_CodigoBarras",
                table: "Variantes");
        }
    }
}
