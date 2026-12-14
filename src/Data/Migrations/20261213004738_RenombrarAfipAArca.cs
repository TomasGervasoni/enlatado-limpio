using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Ecommerce.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenombrarAfipAArca : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(
                name: "FacturasAfip",
                newName: "FacturasArca");

            migrationBuilder.RenameColumn(
                name: "PuntoVentaAfip",
                table: "Sucursales",
                newName: "PuntoVentaArca");

            migrationBuilder.RenameColumn(
                name: "CuitAfip",
                table: "Sucursales",
                newName: "CuitArca");

            migrationBuilder.RenameColumn(
                name: "ClavePrivadaAfipSecretRef",
                table: "Sucursales",
                newName: "ClavePrivadaArcaSecretRef");

            migrationBuilder.RenameColumn(
                name: "CertificadoAfipSecretRef",
                table: "Sucursales",
                newName: "CertificadoArcaSecretRef");

            migrationBuilder.RenameColumn(
                name: "AmbienteAfip",
                table: "Sucursales",
                newName: "AmbienteArca");

            migrationBuilder.RenameIndex(
                name: "IX_Sucursales_EmpresaId_PuntoVentaAfip",
                table: "Sucursales",
                newName: "IX_Sucursales_EmpresaId_PuntoVentaArca");

            migrationBuilder.RenameIndex(
                name: "IX_FacturasAfip_PuntoVenta_NumeroComprobante_Tipo",
                table: "FacturasArca",
                newName: "IX_FacturasArca_PuntoVenta_NumeroComprobante_Tipo");

            migrationBuilder.RenameIndex(
                name: "IX_FacturasAfip_SucursalId",
                table: "FacturasArca",
                newName: "IX_FacturasArca_SucursalId");

            migrationBuilder.RenameIndex(
                name: "IX_FacturasAfip_VentaId",
                table: "FacturasArca",
                newName: "IX_FacturasArca_VentaId");

            migrationBuilder.RenameIndex(
                name: "IX_FacturasAfip_VentaId_SucursalId",
                table: "FacturasArca",
                newName: "IX_FacturasArca_VentaId_SucursalId");

            migrationBuilder.DropPrimaryKey(
                name: "PK_FacturasAfip",
                table: "FacturasArca");

            migrationBuilder.AddPrimaryKey(
                name: "PK_FacturasArca",
                table: "FacturasArca",
                column: "Id");

            migrationBuilder.DropForeignKey(
                name: "FK_FacturasAfip_Ventas_VentaId_SucursalId",
                table: "FacturasArca");

            migrationBuilder.AddForeignKey(
                name: "FK_FacturasArca_Ventas_VentaId_SucursalId",
                table: "FacturasArca",
                columns: new[] { "VentaId", "SucursalId" },
                principalTable: "Ventas",
                principalColumns: new[] { "Id", "SucursalId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FacturasArca_Ventas_VentaId_SucursalId",
                table: "FacturasArca");

            migrationBuilder.AddForeignKey(
                name: "FK_FacturasAfip_Ventas_VentaId_SucursalId",
                table: "FacturasArca",
                columns: new[] { "VentaId", "SucursalId" },
                principalTable: "Ventas",
                principalColumns: new[] { "Id", "SucursalId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.DropPrimaryKey(
                name: "PK_FacturasArca",
                table: "FacturasArca");

            migrationBuilder.AddPrimaryKey(
                name: "PK_FacturasAfip",
                table: "FacturasArca",
                column: "Id");

            migrationBuilder.RenameIndex(
                name: "IX_FacturasArca_VentaId_SucursalId",
                table: "FacturasArca",
                newName: "IX_FacturasAfip_VentaId_SucursalId");

            migrationBuilder.RenameIndex(
                name: "IX_FacturasArca_VentaId",
                table: "FacturasArca",
                newName: "IX_FacturasAfip_VentaId");

            migrationBuilder.RenameIndex(
                name: "IX_FacturasArca_SucursalId",
                table: "FacturasArca",
                newName: "IX_FacturasAfip_SucursalId");

            migrationBuilder.RenameIndex(
                name: "IX_FacturasArca_PuntoVenta_NumeroComprobante_Tipo",
                table: "FacturasArca",
                newName: "IX_FacturasAfip_PuntoVenta_NumeroComprobante_Tipo");

            migrationBuilder.RenameIndex(
                name: "IX_Sucursales_EmpresaId_PuntoVentaArca",
                table: "Sucursales",
                newName: "IX_Sucursales_EmpresaId_PuntoVentaAfip");

            migrationBuilder.RenameColumn(
                name: "AmbienteArca",
                table: "Sucursales",
                newName: "AmbienteAfip");

            migrationBuilder.RenameColumn(
                name: "CertificadoArcaSecretRef",
                table: "Sucursales",
                newName: "CertificadoAfipSecretRef");

            migrationBuilder.RenameColumn(
                name: "ClavePrivadaArcaSecretRef",
                table: "Sucursales",
                newName: "ClavePrivadaAfipSecretRef");

            migrationBuilder.RenameColumn(
                name: "CuitArca",
                table: "Sucursales",
                newName: "CuitAfip");

            migrationBuilder.RenameColumn(
                name: "PuntoVentaArca",
                table: "Sucursales",
                newName: "PuntoVentaAfip");

            migrationBuilder.RenameTable(
                name: "FacturasArca",
                newName: "FacturasAfip");
        }
    }
}
