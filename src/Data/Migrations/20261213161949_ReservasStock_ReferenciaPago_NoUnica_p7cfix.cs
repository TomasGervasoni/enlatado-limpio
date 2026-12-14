using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ecommerce.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReservasStock_ReferenciaPago_NoUnica_p7cfix : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReservasStock_ReferenciaPago",
                table: "ReservasStock");

            migrationBuilder.CreateIndex(
                name: "IX_ReservasStock_ReferenciaPago",
                table: "ReservasStock",
                column: "ReferenciaPago");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReservasStock_ReferenciaPago",
                table: "ReservasStock");

            migrationBuilder.CreateIndex(
                name: "IX_ReservasStock_ReferenciaPago",
                table: "ReservasStock",
                column: "ReferenciaPago",
                unique: true);
        }
    }
}
