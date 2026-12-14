using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ecommerce.Data.Migrations
{
    /// <inheritdoc />
    public partial class IntegrarPedidos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AlicuotaIva",
                table: "VentasDetalle",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 21m);

            migrationBuilder.AddColumn<decimal>(
                name: "CostoUnitario",
                table: "VentasDetalle",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 21m);

            migrationBuilder.AddColumn<string>(
                name: "AmbienteAfip",
                table: "Sucursales",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CertificadoAfipSecretRef",
                table: "Sucursales",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClavePrivadaAfipSecretRef",
                table: "Sucursales",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CondicionIva",
                table: "Sucursales",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "ResponsableInscripto");

            migrationBuilder.AddColumn<string>(
                name: "CuitAfip",
                table: "Sucursales",
                type: "character varying(13)",
                maxLength: 13,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AlicuotaIva",
                table: "Productos",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "MedioPago",
                table: "MovimientosCaja",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Estado",
                table: "FacturasAfip",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Pendiente");

            migrationBuilder.AddColumn<string>(
                name: "Observaciones",
                table: "FacturasAfip",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CantidadRecibida",
                table: "ComprasDetalle",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "CantidadSolicitada",
                table: "ComprasDetalle",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AlterColumn<string>(
                name: "CuitAfip",
                table: "Sucursales",
                type: "character varying(13)",
                maxLength: 13,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "CondicionIva",
                table: "Sucursales",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "ClavePrivadaAfipSecretRef",
                table: "Sucursales",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "CertificadoAfipSecretRef",
                table: "Sucursales",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "AmbienteAfip",
                table: "Sucursales",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);
            // La cantidad anterior representaba lo pendiente; conservar lo ya recibido derivándolo del total ordenado.
            migrationBuilder.Sql("UPDATE \"ComprasDetalle\" SET \"CantidadSolicitada\" = \"Cantidad\", \"CantidadRecibida\" = 0;");

            migrationBuilder.Sql("UPDATE \"FacturasAfip\" SET \"Estado\" = CASE WHEN \"Cae\" > 0 THEN 'Autorizada' WHEN \"XmlResponse\" LIKE 'RECHAZADA:%' THEN 'Rechazada' ELSE 'Pendiente' END, \"Observaciones\" = CASE WHEN \"XmlResponse\" LIKE 'RECHAZADA:%' THEN substring(\"XmlResponse\" from 11) WHEN \"XmlResponse\" LIKE 'PENDIENTE:%' THEN 'Pendiente de conciliación AFIP' ELSE NULL END;");
            migrationBuilder.Sql("UPDATE \"VentasDetalle\" vd SET \"CostoUnitario\" = p.\"PrecioCosto\", \"AlicuotaIva\" = p.\"AlicuotaIva\" FROM \"Productos\" p WHERE p.\"Id\" = vd.\"ProductoId\" AND p.\"SucursalId\" = vd.\"SucursalId\";");
            migrationBuilder.Sql("UPDATE \"Sucursales\" SET \"PuntoVentaAfip\" = GREATEST(1, \"PuntoVentaAfip\");");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AlicuotaIva",
                table: "VentasDetalle");

            migrationBuilder.DropColumn(
                name: "CostoUnitario",
                table: "VentasDetalle");

            migrationBuilder.DropColumn(
                name: "AmbienteAfip",
                table: "Sucursales");

            migrationBuilder.DropColumn(
                name: "CertificadoAfipSecretRef",
                table: "Sucursales");

            migrationBuilder.DropColumn(
                name: "ClavePrivadaAfipSecretRef",
                table: "Sucursales");

            migrationBuilder.DropColumn(
                name: "CondicionIva",
                table: "Sucursales");

            migrationBuilder.DropColumn(
                name: "CuitAfip",
                table: "Sucursales");

            migrationBuilder.DropColumn(
                name: "AlicuotaIva",
                table: "Productos");

            migrationBuilder.DropColumn(
                name: "MedioPago",
                table: "MovimientosCaja");

            migrationBuilder.DropColumn(
                name: "Estado",
                table: "FacturasAfip");

            migrationBuilder.DropColumn(
                name: "Observaciones",
                table: "FacturasAfip");

            migrationBuilder.DropColumn(
                name: "CantidadRecibida",
                table: "ComprasDetalle");

            migrationBuilder.DropColumn(
                name: "CantidadSolicitada",
                table: "ComprasDetalle");
        }
    }
}






