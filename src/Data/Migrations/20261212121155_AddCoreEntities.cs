using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Ecommerce.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCoreEntities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Productos_Id_SucursalId",
                table: "Productos",
                columns: new[] { "Id", "SucursalId" });

            migrationBuilder.CreateTable(
                name: "Cajas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    Nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Activa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Cajas", x => x.Id);
                    table.UniqueConstraint("AK_Cajas_Id_SucursalId", x => new { x.Id, x.SucursalId });
                    table.ForeignKey(
                        name: "FK_Cajas_Sucursales_SucursalId",
                        column: x => x.SucursalId,
                        principalTable: "Sucursales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Clientes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    Documento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Email = table.Column<string>(type: "text", nullable: true),
                    Telefono = table.Column<string>(type: "text", nullable: true),
                    Direccion = table.Column<string>(type: "text", nullable: true),
                    FechaNacimiento = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SaldoCuentaCorriente = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    PuntosFidelidad = table.Column<int>(type: "integer", nullable: false),
                    Activo = table.Column<bool>(type: "boolean", nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clientes", x => x.Id);
                    table.UniqueConstraint("AK_Clientes_Id_SucursalId", x => new { x.Id, x.SucursalId });
                    table.ForeignKey(
                        name: "FK_Clientes_Sucursales_SucursalId",
                        column: x => x.SucursalId,
                        principalTable: "Sucursales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Proveedores",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    Nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Cuit = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    Telefono = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Direccion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Activo = table.Column<bool>(type: "boolean", nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Proveedores", x => x.Id);
                    table.UniqueConstraint("AK_Proveedores_Id_SucursalId", x => new { x.Id, x.SucursalId });
                    table.ForeignKey(
                        name: "FK_Proveedores_Sucursales_SucursalId",
                        column: x => x.SucursalId,
                        principalTable: "Sucursales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Usuarios",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EmpresaId = table.Column<int>(type: "integer", nullable: false),
                    SucursalId = table.Column<int>(type: "integer", nullable: true),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    PasswordHash = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    NombreCompleto = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Rol = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Activo = table.Column<bool>(type: "boolean", nullable: false),
                    Requiere2FA = table.Column<bool>(type: "boolean", nullable: false),
                    UltimoLogin = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Usuarios", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Usuarios_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Usuarios_Sucursales_SucursalId",
                        column: x => x.SucursalId,
                        principalTable: "Sucursales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Compras",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    ProveedorId = table.Column<int>(type: "integer", nullable: false),
                    Fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Compras", x => x.Id);
                    table.UniqueConstraint("AK_Compras_Id_SucursalId", x => new { x.Id, x.SucursalId });
                    table.ForeignKey(
                        name: "FK_Compras_Proveedores_ProveedorId_SucursalId",
                        columns: x => new { x.ProveedorId, x.SucursalId },
                        principalTable: "Proveedores",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Compras_Sucursales_SucursalId",
                        column: x => x.SucursalId,
                        principalTable: "Sucursales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ArqueosCaja",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    CajaId = table.Column<int>(type: "integer", nullable: false),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    Apertura = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Cierre = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EfectivoInicial = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    EfectivoFinal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    EfectivoSistema = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Diferencia = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArqueosCaja", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ArqueosCaja_Cajas_CajaId_SucursalId",
                        columns: x => new { x.CajaId, x.SucursalId },
                        principalTable: "Cajas",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ArqueosCaja_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MovimientosCaja",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    CajaId = table.Column<int>(type: "integer", nullable: false),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    Tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Descripcion = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovimientosCaja", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MovimientosCaja_Cajas_CajaId_SucursalId",
                        columns: x => new { x.CajaId, x.SucursalId },
                        principalTable: "Cajas",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimientosCaja_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MovimientosStock",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    ProductoId = table.Column<int>(type: "integer", nullable: false),
                    VarianteId = table.Column<int>(type: "integer", nullable: true),
                    Cantidad = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Referencia = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    Fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovimientosStock", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MovimientosStock_Productos_ProductoId_SucursalId",
                        columns: x => new { x.ProductoId, x.SucursalId },
                        principalTable: "Productos",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimientosStock_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MovimientosStock_Variantes_VarianteId",
                        column: x => x.VarianteId,
                        principalTable: "Variantes",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "RefreshTokens",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    JwtId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Expira = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Revocado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RevocadoPor = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ReemplazadoPor = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefreshTokens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RefreshTokens_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TotpSecrets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    SecretBase32 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Verificado = table.Column<bool>(type: "boolean", nullable: false),
                    VerificadoEn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VentanaPermitida = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TotpSecrets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TotpSecrets_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Ventas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    ClienteId = table.Column<int>(type: "integer", nullable: true),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    CajaId = table.Column<int>(type: "integer", nullable: false),
                    Fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Descuento = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ventas", x => x.Id);
                    table.UniqueConstraint("AK_Ventas_Id_SucursalId", x => new { x.Id, x.SucursalId });
                    table.ForeignKey(
                        name: "FK_Ventas_Cajas_CajaId_SucursalId",
                        columns: x => new { x.CajaId, x.SucursalId },
                        principalTable: "Cajas",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ventas_Clientes_ClienteId_SucursalId",
                        columns: x => new { x.ClienteId, x.SucursalId },
                        principalTable: "Clientes",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ventas_Sucursales_SucursalId",
                        column: x => x.SucursalId,
                        principalTable: "Sucursales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Ventas_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ComprasDetalle",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    CompraId = table.Column<int>(type: "integer", nullable: false),
                    ProductoId = table.Column<int>(type: "integer", nullable: false),
                    VarianteId = table.Column<int>(type: "integer", nullable: true),
                    Cantidad = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    PrecioUnitario = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprasDetalle", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprasDetalle_Compras_CompraId_SucursalId",
                        columns: x => new { x.CompraId, x.SucursalId },
                        principalTable: "Compras",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ComprasDetalle_Productos_ProductoId",
                        column: x => x.ProductoId,
                        principalTable: "Productos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ComprasDetalle_Variantes_VarianteId",
                        column: x => x.VarianteId,
                        principalTable: "Variantes",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CtaCteMovimientos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    ClienteId = table.Column<int>(type: "integer", nullable: false),
                    VentaId = table.Column<int>(type: "integer", nullable: true),
                    Monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Descripcion = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CtaCteMovimientos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CtaCteMovimientos_Clientes_ClienteId_SucursalId",
                        columns: x => new { x.ClienteId, x.SucursalId },
                        principalTable: "Clientes",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CtaCteMovimientos_Ventas_VentaId",
                        column: x => x.VentaId,
                        principalTable: "Ventas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "FacturasAfip",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    VentaId = table.Column<int>(type: "integer", nullable: false),
                    Cae = table.Column<long>(type: "bigint", nullable: false),
                    VencimientoCae = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PuntoVenta = table.Column<int>(type: "integer", nullable: false),
                    NumeroComprobante = table.Column<int>(type: "integer", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    XmlRequest = table.Column<string>(type: "text", nullable: true),
                    XmlResponse = table.Column<string>(type: "text", nullable: true),
                    PdfUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Autorizada = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacturasAfip", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FacturasAfip_Ventas_VentaId_SucursalId",
                        columns: x => new { x.VentaId, x.SucursalId },
                        principalTable: "Ventas",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Pagos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    VentaId = table.Column<int>(type: "integer", nullable: false),
                    Medio = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ReferenciaExterna = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Metadatos = table.Column<Dictionary<string, string>>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pagos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Pagos_Ventas_VentaId_SucursalId",
                        columns: x => new { x.VentaId, x.SucursalId },
                        principalTable: "Ventas",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "VentasDetalle",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    VentaId = table.Column<int>(type: "integer", nullable: false),
                    ProductoId = table.Column<int>(type: "integer", nullable: false),
                    VarianteId = table.Column<int>(type: "integer", nullable: true),
                    Cantidad = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    PrecioUnitario = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Descuento = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VentasDetalle", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VentasDetalle_Productos_ProductoId",
                        column: x => x.ProductoId,
                        principalTable: "Productos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_VentasDetalle_Variantes_VarianteId",
                        column: x => x.VarianteId,
                        principalTable: "Variantes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_VentasDetalle_Ventas_VentaId_SucursalId",
                        columns: x => new { x.VentaId, x.SucursalId },
                        principalTable: "Ventas",
                        principalColumns: new[] { "Id", "SucursalId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Productos_SucursalId",
                table: "Productos",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_ArqueosCaja_CajaId_SucursalId",
                table: "ArqueosCaja",
                columns: new[] { "CajaId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_ArqueosCaja_SucursalId",
                table: "ArqueosCaja",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_ArqueosCaja_UsuarioId",
                table: "ArqueosCaja",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Cajas_SucursalId",
                table: "Cajas",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_Clientes_SucursalId",
                table: "Clientes",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_Clientes_SucursalId_Documento",
                table: "Clientes",
                columns: new[] { "SucursalId", "Documento" });

            migrationBuilder.CreateIndex(
                name: "IX_Compras_ProveedorId_SucursalId",
                table: "Compras",
                columns: new[] { "ProveedorId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_Compras_SucursalId",
                table: "Compras",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_Compras_SucursalId_Fecha",
                table: "Compras",
                columns: new[] { "SucursalId", "Fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_ComprasDetalle_CompraId_SucursalId",
                table: "ComprasDetalle",
                columns: new[] { "CompraId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_ComprasDetalle_ProductoId",
                table: "ComprasDetalle",
                column: "ProductoId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprasDetalle_SucursalId",
                table: "ComprasDetalle",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprasDetalle_VarianteId",
                table: "ComprasDetalle",
                column: "VarianteId");

            migrationBuilder.CreateIndex(
                name: "IX_CtaCteMovimientos_ClienteId_SucursalId",
                table: "CtaCteMovimientos",
                columns: new[] { "ClienteId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_CtaCteMovimientos_SucursalId",
                table: "CtaCteMovimientos",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_CtaCteMovimientos_SucursalId_ClienteId_Fecha",
                table: "CtaCteMovimientos",
                columns: new[] { "SucursalId", "ClienteId", "Fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_CtaCteMovimientos_VentaId",
                table: "CtaCteMovimientos",
                column: "VentaId");

            migrationBuilder.CreateIndex(
                name: "IX_FacturasAfip_PuntoVenta_NumeroComprobante_Tipo",
                table: "FacturasAfip",
                columns: new[] { "PuntoVenta", "NumeroComprobante", "Tipo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FacturasAfip_SucursalId",
                table: "FacturasAfip",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_FacturasAfip_VentaId",
                table: "FacturasAfip",
                column: "VentaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FacturasAfip_VentaId_SucursalId",
                table: "FacturasAfip",
                columns: new[] { "VentaId", "SucursalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosCaja_CajaId_SucursalId",
                table: "MovimientosCaja",
                columns: new[] { "CajaId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosCaja_SucursalId",
                table: "MovimientosCaja",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosCaja_UsuarioId",
                table: "MovimientosCaja",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_ProductoId_SucursalId",
                table: "MovimientosStock",
                columns: new[] { "ProductoId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_SucursalId",
                table: "MovimientosStock",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_SucursalId_Fecha",
                table: "MovimientosStock",
                columns: new[] { "SucursalId", "Fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_UsuarioId",
                table: "MovimientosStock",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_VarianteId",
                table: "MovimientosStock",
                column: "VarianteId");

            migrationBuilder.CreateIndex(
                name: "IX_Pagos_SucursalId",
                table: "Pagos",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_Pagos_VentaId_SucursalId",
                table: "Pagos",
                columns: new[] { "VentaId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_Proveedores_SucursalId",
                table: "Proveedores",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_Proveedores_SucursalId_Cuit",
                table: "Proveedores",
                columns: new[] { "SucursalId", "Cuit" });

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_SucursalId",
                table: "RefreshTokens",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_TokenHash",
                table: "RefreshTokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_UsuarioId",
                table: "RefreshTokens",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_TotpSecrets_SucursalId",
                table: "TotpSecrets",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_TotpSecrets_UsuarioId",
                table: "TotpSecrets",
                column: "UsuarioId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Usuarios_EmpresaId_Email",
                table: "Usuarios",
                columns: new[] { "EmpresaId", "Email" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Usuarios_SucursalId",
                table: "Usuarios",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_Ventas_CajaId_SucursalId",
                table: "Ventas",
                columns: new[] { "CajaId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_Ventas_ClienteId_SucursalId",
                table: "Ventas",
                columns: new[] { "ClienteId", "SucursalId" });

            migrationBuilder.CreateIndex(
                name: "IX_Ventas_SucursalId",
                table: "Ventas",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_Ventas_SucursalId_Fecha",
                table: "Ventas",
                columns: new[] { "SucursalId", "Fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_Ventas_UsuarioId",
                table: "Ventas",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_VentasDetalle_ProductoId",
                table: "VentasDetalle",
                column: "ProductoId");

            migrationBuilder.CreateIndex(
                name: "IX_VentasDetalle_SucursalId",
                table: "VentasDetalle",
                column: "SucursalId");

            migrationBuilder.CreateIndex(
                name: "IX_VentasDetalle_VarianteId",
                table: "VentasDetalle",
                column: "VarianteId");

            migrationBuilder.CreateIndex(
                name: "IX_VentasDetalle_VentaId_SucursalId",
                table: "VentasDetalle",
                columns: new[] { "VentaId", "SucursalId" });

            migrationBuilder.Sql("""
                DO $$
                DECLARE tabla text;
                BEGIN
                  FOREACH tabla IN ARRAY ARRAY['Productos','Clientes','Ventas','Cajas','Proveedores','Compras','VentasDetalle','Pagos','FacturasAfip','MovimientosCaja','ArqueosCaja','ComprasDetalle','MovimientosStock','CtaCteMovimientos','RefreshTokens','TotpSecrets']
                  LOOP
                    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', tabla);
                    EXECUTE format('DROP POLICY IF EXISTS tenant_isolation ON %I', tabla);
                    EXECUTE format('CREATE POLICY tenant_isolation ON %I USING ("SucursalId" = NULLIF(current_setting(''app.current_sucursal'', true), '''')::integer) WITH CHECK ("SucursalId" = NULLIF(current_setting(''app.current_sucursal'', true), '''')::integer)', tabla);
                  END LOOP;
                END $$;
                """);
            migrationBuilder.Sql("""
                ALTER TABLE "Variantes" ENABLE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS tenant_isolation ON "Variantes";
                CREATE POLICY tenant_isolation ON "Variantes"
                  USING (EXISTS (SELECT 1 FROM "Productos" p WHERE p."Id" = "ProductoId" AND p."SucursalId" = NULLIF(current_setting('app.current_sucursal', true), '')::integer))
                  WITH CHECK (EXISTS (SELECT 1 FROM "Productos" p WHERE p."Id" = "ProductoId" AND p."SucursalId" = NULLIF(current_setting('app.current_sucursal', true), '')::integer));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP POLICY IF EXISTS tenant_isolation ON \"Variantes\"; ALTER TABLE \"Variantes\" DISABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("""
                DO $$
                DECLARE tabla text;
                BEGIN
                  FOREACH tabla IN ARRAY ARRAY['Clientes','Ventas','Cajas','Proveedores','Compras','VentasDetalle','Pagos','FacturasAfip','MovimientosCaja','ArqueosCaja','ComprasDetalle','MovimientosStock','CtaCteMovimientos','RefreshTokens','TotpSecrets']
                  LOOP
                    EXECUTE format('DROP POLICY IF EXISTS tenant_isolation ON %I', tabla);
                    EXECUTE format('ALTER TABLE %I DISABLE ROW LEVEL SECURITY', tabla);
                  END LOOP;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "ArqueosCaja");

            migrationBuilder.DropTable(
                name: "ComprasDetalle");

            migrationBuilder.DropTable(
                name: "CtaCteMovimientos");

            migrationBuilder.DropTable(
                name: "FacturasAfip");

            migrationBuilder.DropTable(
                name: "MovimientosCaja");

            migrationBuilder.DropTable(
                name: "MovimientosStock");

            migrationBuilder.DropTable(
                name: "Pagos");

            migrationBuilder.DropTable(
                name: "RefreshTokens");

            migrationBuilder.DropTable(
                name: "TotpSecrets");

            migrationBuilder.DropTable(
                name: "VentasDetalle");

            migrationBuilder.DropTable(
                name: "Compras");

            migrationBuilder.DropTable(
                name: "Ventas");

            migrationBuilder.DropTable(
                name: "Proveedores");

            migrationBuilder.DropTable(
                name: "Cajas");

            migrationBuilder.DropTable(
                name: "Clientes");

            migrationBuilder.DropTable(
                name: "Usuarios");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Productos_Id_SucursalId",
                table: "Productos");

            migrationBuilder.DropIndex(
                name: "IX_Productos_SucursalId",
                table: "Productos");
        }
    }
}
