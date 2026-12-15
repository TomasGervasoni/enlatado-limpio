using Ecommerce.Api.Common;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Ecommerce.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Ecommerce.Api.Services.Barcodes;

/// <summary>
/// Servicio principal de códigos de barras: validación, generación interna, parseo balanza, asignación a variantes.
/// </summary>
public sealed class BarcodeService
{
    private readonly AppDbContext _db;
    private readonly BarcodeOptions _options;
    private readonly IInternalBarcodeGenerator _generator;
    private readonly IScaleBarcodeParser _scaleParser;

    public BarcodeService(AppDbContext db, BarcodeOptions options, IInternalBarcodeGenerator generator, IScaleBarcodeParser scaleParser)
    {
        _db = db;
        _options = options;
        _generator = generator;
        _scaleParser = scaleParser;
    }

    /// <summary>
    /// Valida cualquier código EAN/UPC (EAN-13, EAN-8, UPC-A).
    /// </summary>
    public bool Validar(string? codigo) => BarcodeValidator.Validar(codigo);

    /// <summary>
    /// Valida específicamente EAN-13.
    /// </summary>
    public bool ValidarEan13(string? codigo) => BarcodeValidator.ValidarEan13(codigo);

    /// <summary>
    /// Valida específicamente EAN-8.
    /// </summary>
    public bool ValidarEan8(string? codigo) => BarcodeValidator.ValidarEan8(codigo);

    /// <summary>
    /// Valida específicamente UPC-A.
    /// </summary>
    public bool ValidarUpcA(string? codigo) => BarcodeValidator.ValidarUpcA(codigo);

    /// <summary>
    /// Normaliza UPC-A a EAN-13 (agrega 0 al frente) para búsquedas unificadas.
    /// </summary>
    public string? NormalizarUpcAaEan13(string? upcA) => BarcodeValidator.NormalizarUpcAaEan13(upcA);

    /// <summary>
    /// Detecta el tipo de código de barras.
    /// </summary>
    public BarcodeType DetectarTipo(string? codigo) => BarcodeValidator.DetectarTipo(codigo);

    /// <summary>
    /// Verifica si un código es un código interno propio (empieza con PrefijoInterno).
    /// </summary>
    public bool EsCodigoInterno(string? codigo) => _generator.EsCodigoInterno(codigo, _options.PrefijoInterno);

    /// <summary>
    /// Verifica si un código es de balanza (empieza con alguno de los PrefijosBalanza).
    /// </summary>
    public bool EsCodigoBalanza(string? codigo) => _scaleParser.EsCodigoBalanza(codigo, _options.PrefijosBalanza);

    /// <summary>
    /// Genera el siguiente código interno disponible para la sucursal actual.
    /// Unicidad garantizada en la propia BD: un solo statement atómico
    /// INSERT ... ON CONFLICT DO UPDATE que incrementa la secuencia y devuelve el valor
    /// (bloquea la fila bajo concurrencia; no puede devolver dos veces el mismo número).
    /// Todos los valores van como parámetros (@sucursal, @prefijo): NUNCA interpolamos
    /// strings en el SQL (eso sería SQL injection, ver EF1002).
    /// </summary>
    public async Task<string> GenerarCodigoInternoAsync(int sucursalId, CancellationToken ct = default)
    {
        if (sucursalId <= 0)
            throw new ArgumentOutOfRangeException(nameof(sucursalId), "SucursalId debe ser > 0");

        long secuencia = await ObtenerSiguienteSecuenciaAsync(sucursalId, _options.PrefijoInterno, ct);

        // Generar código completo con dígito verificador
        return await _generator.GenerarSiguienteAsync(
            sucursalId,
            _options.PrefijoInterno,
            () => Task.FromResult(secuencia),
            ct);
    }

    /// <summary>
    /// Incremento atómico de la secuencia (SucursalId, Prefijo) vía ADO.NET parameterizado
    /// dentro de una transacción explícita. ON CONFLICT DO UPDATE toma lock de fila sobre
    /// la fila existente, así que N transacciones concurrentes reciben N números distintos.
    /// </summary>
    private async Task<long> ObtenerSiguienteSecuenciaAsync(int sucursalId, string prefijo, CancellationToken ct)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var conn = _db.Database.GetDbConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO "BarcodeSequences" ("SucursalId", "Prefijo", "UltimoNumero", "Creado")
            VALUES (@sucursal, @prefijo, 1, NOW())
            ON CONFLICT ("SucursalId", "Prefijo")
            DO UPDATE SET "UltimoNumero" = "BarcodeSequences"."UltimoNumero" + 1, "Actualizado" = NOW()
            RETURNING "UltimoNumero"
            """;
        cmd.Transaction = _db.Database.CurrentTransaction!.GetDbTransaction();
        var pSucursal = cmd.CreateParameter();
        pSucursal.ParameterName = "@sucursal";
        pSucursal.Value = sucursalId;
        cmd.Parameters.Add(pSucursal);
        var pPrefijo = cmd.CreateParameter();
        pPrefijo.ParameterName = "@prefijo";
        pPrefijo.Value = prefijo;
        cmd.Parameters.Add(pPrefijo);

        var result = await cmd.ExecuteScalarAsync(ct);
        await tx.CommitAsync(ct);
        return Convert.ToInt64(result);
    }

    /// <summary>
    /// Parsea un código de balanza según formato configurado (modo PESO o PRECIO).
    /// Devuelve PLU + cantidad (kg) o importe.
    /// </summary>
    public ScaleBarcodeParseResult ParsearCodigoBalanza(string? codigo, ScaleBarcodeFormat? format = null)
    {
        format ??= new ScaleBarcodeFormat
        {
            PrefijoBalanza = _options.PrefijosBalanza.FirstOrDefault(p => codigo?.StartsWith(p) == true) ?? "2",
            PluLength = 5,
            ValorLength = 5,
            Modo = ScaleMode.Peso,
            DecimalesPeso = _options.Balanza.DecimalesPeso,
            DecimalesImporte = _options.Balanza.DecimalesImporte
        };

        return _scaleParser.Parsear(codigo, format);
    }

    /// <summary>
    /// Asigna un código de barras interno a una variante que no tiene.
    /// Genera uno nuevo si no se provee, o valida el provisto.
    /// </summary>
    public async Task<Result<string>> AsignarCodigoAVarianteAsync(int varianteId, string? codigoPropuesto = null, CancellationToken ct = default)
    {
        var variante = await _db.Variantes
            .Include(v => v.Producto)
            .FirstOrDefaultAsync(v => v.Id == varianteId, ct);

        if (variante is null)
            return Result<string>.Failure("Variante no encontrada");

        if (variante.Producto is null)
            return Result<string>.Failure("Producto padre no encontrado");

        int sucursalId = variante.Producto.SucursalId;

        // Si ya tiene código, no sobrescribir
        if (!string.IsNullOrWhiteSpace(variante.CodigoBarras))
            return Result<string>.Failure($"La variante ya tiene código de barras: {variante.CodigoBarras}");

        string codigoFinal;

        if (!string.IsNullOrWhiteSpace(codigoPropuesto))
        {
            // Validar código propuesto
            codigoPropuesto = codigoPropuesto.Trim();

            if (!BarcodeValidator.Validar(codigoPropuesto))
                return Result<string>.Failure("Código propuesto inválido (formato o dígito verificador incorrecto)");

            // Verificar unicidad en la sucursal (índice filtrado en BD + validación app)
            bool existe = await _db.Variantes
                .Where(v => v.CodigoBarras == codigoPropuesto && v.Producto.SucursalId == sucursalId)
                .AnyAsync(ct);

            if (existe)
                return Result<string>.Failure($"El código {codigoPropuesto} ya existe en esta sucursal");

            // Verificar que no sea un código de balanza (evitar colisión)
            if (EsCodigoBalanza(codigoPropuesto))
                return Result<string>.Failure("El código propuesto colisiona con prefijos de balanza");

            codigoFinal = codigoPropuesto;
        }
        else
        {
            // Generar código interno automático
            codigoFinal = await GenerarCodigoInternoAsync(sucursalId, ct);
        }

        variante.CodigoBarras = codigoFinal;
        await _db.SaveChangesAsync(ct);

        return Result<string>.Success(codigoFinal);
    }

    /// <summary>
    /// Busca producto/variante por código de barras (escaneo único).
    /// Prioridad: 1) Variante con CodigoBarras, 2) Producto con CodigoBarras en Atributos, 3) Balanza.
    /// </summary>
    public async Task<ScanResult> EscanearAsync(string codigo, int sucursalId, CancellationToken ct = default)
    {
        // Normalizar UPC-A → EAN-13 para búsqueda
        string codigoNormalizado = NormalizarUpcAaEan13(codigo) ?? codigo;

        // 1. Buscar en Variantes (tienen CodigoBarras explícito)
        var variante = await _db.Variantes
            .Include(v => v.Producto)
            .Where(v => v.CodigoBarras == codigoNormalizado && v.Producto.SucursalId == sucursalId && v.Activa)
            .FirstOrDefaultAsync(ct);

        if (variante is not null)
        {
            return new ScanResult(
                Tipo: ScanType.Variante,
                ProductoId: variante.ProductoId,
                ProductoNombre: variante.Producto.Nombre,
                VarianteId: variante.Id,
                VarianteNombre: variante.Nombre,
                Talle: variante.Talle,
                Color: variante.Color,
                PrecioFinal: variante.Producto.PrecioLista + variante.PrecioExtra,
                StockActual: variante.StockActual,
                Unidad: variante.Producto.Unidad,
                CodigoBarras: codigoNormalizado,
                CantidadKg: null,
                Importe: null
            );
        }

        // 2. Buscar en Productos (código de barras en Atributos["codigoBarras"]).
        // OJO: Dictionary.ContainsKey/indexer sobre el jsonb NO se traducen a SQL en EF
        // (InvalidOperationException en runtime), así que filtramos con SQL raw
        // parameterizado: "Atributos" ->> 'codigoBarras' (el ->> es el operador jsonb de Postgres).
        var producto = await _db.Productos
            .FromSql($"""SELECT * FROM "Productos" WHERE "Atributos" ->> 'codigoBarras' = {codigoNormalizado}""")
            .FirstOrDefaultAsync(p => p.SucursalId == sucursalId && p.Activo, ct);

        if (producto is not null)
        {
            // Si tiene variantes, el stock está en la variante "única" (sin talle/color específico)
            // Por simplicidad, devolvemos el producto base
            return new ScanResult(
                Tipo: ScanType.Producto,
                ProductoId: producto.Id,
                ProductoNombre: producto.Nombre,
                VarianteId: null,
                VarianteNombre: null,
                Talle: null,
                Color: null,
                PrecioFinal: producto.PrecioLista,
                StockActual: producto.TieneVariantes ? 0 : producto.StockActual,
                Unidad: producto.Unidad,
                CodigoBarras: producto.Atributos["codigoBarras"],
                CantidadKg: null,
                Importe: null
            );
        }

        // 3. Intentar parsear como código de balanza
        if (EsCodigoBalanza(codigoNormalizado))
        {
            var parseResult = ParsearCodigoBalanza(codigoNormalizado);

            if (parseResult.IsValid && parseResult.Plu.HasValue)
            {
                // Buscar producto por PLU en Atributos["pluBalanza"] (jsonb ->> parameterizado)
                // Usamos FromSqlRaw con un DTO simple para evitar problemas de mapeo de entidad (Atributos jsonb con boolean)
                string pluStr = parseResult.Plu.Value.ToString();
                
                // DTO simple para el resultado del query
                var sql = """
                    SELECT "Id", "Nombre", "PrecioLista", "StockActual", "Unidad"
                    FROM "Productos"
                    WHERE "Atributos" ->> 'pluBalanza' = @plu
                    AND "SucursalId" = @sucursalId
                    AND "Activo" = true
                    AND "Unidad" = 'Kilogramo'
                    LIMIT 1
                    """;
                
                var result = await _db.Database
                    .SqlQueryRaw<BalanzaProductoDto>(sql, 
                        new Npgsql.NpgsqlParameter("@plu", pluStr),
                        new Npgsql.NpgsqlParameter("@sucursalId", sucursalId))
                    .FirstOrDefaultAsync(ct);

                if (result is not null)
                {
                    return new ScanResult(
                        Tipo: ScanType.Balanza,
                        ProductoId: result.Id,
                        ProductoNombre: result.Nombre,
                        VarianteId: null,
                        VarianteNombre: null,
                        Talle: null,
                        Color: null,
                        PrecioFinal: result.PrecioLista,
                        StockActual: result.StockActual,
                        Unidad: Enum.Parse<UnidadMedida>(result.Unidad),
                        CodigoBarras: codigoNormalizado,
                        CantidadKg: parseResult.CantidadKg,
                        Importe: parseResult.Importe
                    );
                }

                // PLU no encontrado en BD
                return new ScanResult(
                    Tipo: ScanType.Desconocido,
                    ProductoId: null,
                    ProductoNombre: null,
                    VarianteId: null,
                    VarianteNombre: null,
                    Talle: null,
                    Color: null,
                    PrecioFinal: null,
                    StockActual: null,
                    Unidad: null,
                    CodigoBarras: codigoNormalizado,
                    CantidadKg: parseResult.CantidadKg,
                    Importe: parseResult.Importe,
                    ErrorMessage: $"PLU {parseResult.Plu} no encontrado en esta sucursal"
                );
            }
        }

        // 4. No encontrado
        return new ScanResult(
            Tipo: ScanType.Desconocido,
            ProductoId: null,
            ProductoNombre: null,
            VarianteId: null,
            VarianteNombre: null,
            Talle: null,
            Color: null,
            PrecioFinal: null,
            StockActual: null,
            Unidad: null,
            CodigoBarras: codigoNormalizado,
            CantidadKg: null,
            Importe: null,
            ErrorMessage: "Código no encontrado en esta sucursal"
        );
    }

    /// <summary>
    /// Obtiene datos para impresión de etiquetas (nombre, talle, color, precio final, código).
    /// </summary>
    public async Task<IReadOnlyList<EtiquetaData>> ObtenerDatosEtiquetasAsync(IReadOnlyList<int> varianteIds, int copias, int sucursalId, CancellationToken ct = default)
    {
        if (varianteIds.Count == 0 || copias <= 0)
            return Array.Empty<EtiquetaData>();

        var variantes = await _db.Variantes
            .Include(v => v.Producto)
            .Where(v => varianteIds.Contains(v.Id) && v.Producto.SucursalId == sucursalId && v.Activa)
            .ToListAsync(ct);

        var resultado = new List<EtiquetaData>();

        foreach (var id in varianteIds)
        {
            var v = variantes.FirstOrDefault(x => x.Id == id);
            if (v is null) continue;

            string codigo = v.CodigoBarras ?? v.Producto.Atributos.GetValueOrDefault("codigoBarras") ?? $"VAR-{v.Id}";

            for (int i = 0; i < copias; i++)
            {
                resultado.Add(new EtiquetaData(
                    Nombre: v.Producto.Nombre,
                    Talle: v.Talle,
                    Color: v.Color,
                    PrecioFinal: v.Producto.PrecioLista + v.PrecioExtra,
                    CodigoBarras: codigo,
                    VarianteId: v.Id
                ));
            }
        }

        return resultado;
    }
}

/// <summary>
/// Resultado de escaneo unificado.
/// </summary>
public sealed record ScanResult(
    ScanType Tipo,
    int? ProductoId,
    string? ProductoNombre,
    int? VarianteId,
    string? VarianteNombre,
    string? Talle,
    string? Color,
    decimal? PrecioFinal,
    decimal? StockActual,
    UnidadMedida? Unidad,
    string CodigoBarras,
    decimal? CantidadKg,
    decimal? Importe,
    string? ErrorMessage = null
);

/// <summary>
/// Tipo de resultado de escaneo.
/// </summary>
public enum ScanType
{
    Variante,      // Variante con talle/color/precio/stock
    Producto,      // Producto simple (sin variantes)
    Balanza,       // Producto pesado (con cantidad/importe calculados)
    Desconocido    // No encontrado
}

/// <summary>
/// Datos para impresión de etiquetas (el front las imprime con CSS).
/// </summary>
public sealed record EtiquetaData(
    string Nombre,
    string? Talle,
    string? Color,
    decimal PrecioFinal,
    string CodigoBarras,
    int VarianteId
);

/// <summary>
/// DTO para resultado de query de producto de balanza (evita mapear entidad completa con Atributos jsonb).
/// </summary>
internal sealed record BalanzaProductoDto(
    int Id,
    string Nombre,
    decimal PrecioLista,
    decimal StockActual,
    string Unidad
);