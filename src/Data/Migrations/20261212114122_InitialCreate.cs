using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Ecommerce.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Empresas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RazonSocial = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Cuit = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    LogoUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Plan = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PlanExpira = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Activa = table.Column<bool>(type: "boolean", nullable: false),
                    Creada = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Empresas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Sucursales",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EmpresaId = table.Column<int>(type: "integer", nullable: false),
                    Nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Direccion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Telefono = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PuntoVentaAfip = table.Column<int>(type: "integer", nullable: false),
                    EsPrincipal = table.Column<bool>(type: "boolean", nullable: false),
                    Activa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sucursales", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Sucursales_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Productos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SucursalId = table.Column<int>(type: "integer", nullable: false),
                    Codigo = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Descripcion = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ImagenUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Modelo3dUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    VideoReelUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PrecioLista = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    PrecioCosto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    StockActual = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    StockMinimo = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Unidad = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    TieneVariantes = table.Column<bool>(type: "boolean", nullable: false),
                    Activo = table.Column<bool>(type: "boolean", nullable: false),
                    Creado = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Actualizado = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Atributos = table.Column<Dictionary<string, string>>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Productos", x => x.Id);
                    table.CheckConstraint("CK_Productos_PrecioCosto_NoNegativo", "\"PrecioCosto\" >= 0");
                    table.CheckConstraint("CK_Productos_PrecioLista_NoNegativo", "\"PrecioLista\" >= 0");
                    table.CheckConstraint("CK_Productos_StockActual_NoNegativo", "\"StockActual\" >= 0");
                    table.CheckConstraint("CK_Productos_StockMinimo_NoNegativo", "\"StockMinimo\" >= 0");
                    table.ForeignKey(
                        name: "FK_Productos_Sucursales_SucursalId",
                        column: x => x.SucursalId,
                        principalTable: "Sucursales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Variantes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProductoId = table.Column<int>(type: "integer", nullable: false),
                    Sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Atributos = table.Column<Dictionary<string, string>>(type: "jsonb", nullable: false),
                    PrecioExtra = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    StockActual = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    StockMinimo = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Activa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Variantes", x => x.Id);
                    table.CheckConstraint("CK_Variantes_StockActual_NoNegativo", "\"StockActual\" >= 0");
                    table.CheckConstraint("CK_Variantes_StockMinimo_NoNegativo", "\"StockMinimo\" >= 0");
                    table.ForeignKey(
                        name: "FK_Variantes_Productos_ProductoId",
                        column: x => x.ProductoId,
                        principalTable: "Productos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Empresas",
                columns: new[] { "Id", "Activa", "Creada", "Cuit", "LogoUrl", "Plan", "PlanExpira", "RazonSocial" },
                values: new object[] { 1, true, new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), "20-12345678-9", null, "SaaS", null, "Enlatado Demo S.A." });

            migrationBuilder.InsertData(
                table: "Sucursales",
                columns: new[] { "Id", "Activa", "Direccion", "Email", "EmpresaId", "EsPrincipal", "Nombre", "PuntoVentaAfip", "Telefono" },
                values: new object[] { 1, true, null, null, 1, true, "Sucursal Centro (Demo)", 1, null });

            // Seeds demo de Productos y Variantes cargados a mano: ver nota en
            // AppDbContext (el differ de EF Core 8 no compara bien los seeds
            // Dictionary sobre jsonb y generaría UpdateData espurios).
            // Un ejemplo por unidad de la tarea: Unidad / Kilogramo / Metro / Pack.
            // El producto 5 tiene TieneVariantes=true y stock 0 a propósito:
            // el stock útil vive en sus variantes, para no contar dos veces.
            migrationBuilder.InsertData(
                table: "Productos",
                columns: new[] { "Id", "Activo", "Actualizado", "Atributos", "Codigo", "Creado", "Descripcion", "ImagenUrl", "Modelo3dUrl", "Nombre", "PrecioCosto", "PrecioLista", "StockActual", "StockMinimo", "SucursalId", "TieneVariantes", "Unidad", "VideoReelUrl" },
                values: new object[,]
                {
                    { 1, true, null, new Dictionary<string, string> { ["categoria"] = "bebidas", ["marca"] = "Demo" }, "SKU-DEMO-U001", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, "Gaseosa 500 ml (Demo)", 1100m, 1800m, 24m, 5m, 1, false, "Unidad", null },
                    { 2, true, null, new Dictionary<string, string> { ["categoria"] = "corralon", ["material"] = "arena" }, "ARENA-DEMO-001", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, "Arena gruesa por kg (Demo)", 280m, 450m, 125.500m, 10m, 1, false, "Kilogramo", null },
                    { 3, true, null, new Dictionary<string, string> { ["categoria"] = "electricidad", ["seccion"] = "2.5" }, "CABLE-DEMO-001", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, "Cable 2,5 mm por metro (Demo)", 750m, 1200m, 48.250m, 5m, 1, false, "Metro", null },
                    { 4, true, null, new Dictionary<string, string> { ["categoria"] = "bebidas", ["contenido"] = "6" }, "PACK-DEMO-X6", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, "Gaseosa pack x6 (Demo)", 6200m, 9500m, 7m, 2m, 1, false, "Pack", null },
                    { 5, true, null, new Dictionary<string, string> { ["categoria"] = "indumentaria" }, "ZAP-DEMO-001", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, "Zapatillas urbanas (Demo)", 27000m, 45000m, 0m, 0m, 1, true, "Unidad", null }
                });

            migrationBuilder.InsertData(
                table: "Variantes",
                columns: new[] { "Id", "Activa", "Atributos", "Nombre", "PrecioExtra", "ProductoId", "Sku", "StockActual", "StockMinimo" },
                values: new object[,]
                {
                    { 1, true, new Dictionary<string, string> { ["talle"] = "42", ["color"] = "rojo" }, "Talle 42 / Rojo", 0m, 5, "ZAP-DEMO-42-ROJO", 3m, 2m },
                    { 2, true, new Dictionary<string, string> { ["talle"] = "43", ["color"] = "negro" }, "Talle 43 / Negro", 200m, 5, "ZAP-DEMO-43-NEGRO", 5m, 2m }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Empresas_Cuit",
                table: "Empresas",
                column: "Cuit",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Productos_Atributos",
                table: "Productos",
                column: "Atributos")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "IX_Productos_SucursalId_Activo",
                table: "Productos",
                columns: new[] { "SucursalId", "Activo" });

            migrationBuilder.CreateIndex(
                name: "IX_Productos_SucursalId_Codigo",
                table: "Productos",
                columns: new[] { "SucursalId", "Codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sucursales_EmpresaId_PuntoVentaAfip",
                table: "Sucursales",
                columns: new[] { "EmpresaId", "PuntoVentaAfip" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Variantes_Atributos",
                table: "Variantes",
                column: "Atributos")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "IX_Variantes_ProductoId_Sku",
                table: "Variantes",
                columns: new[] { "ProductoId", "Sku" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Variantes");

            migrationBuilder.DropTable(
                name: "Productos");

            migrationBuilder.DropTable(
                name: "Sucursales");

            migrationBuilder.DropTable(
                name: "Empresas");
        }
    }
}
