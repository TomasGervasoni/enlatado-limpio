using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Services.Arca;

public sealed record FacturaArcaResultado(int VentaId, EstadoFacturaArca Estado, int Tipo, int PuntoVenta, int Numero, long? Cae, DateTime? VencimientoCae, string? Observaciones);

public sealed class ArcaBillingService(AppDbContext db, IArcaClient arca, IArcaTenantConfigProvider configs)
{
    public async Task<FacturaArcaResultado?> ConsultarAsync(int sucursalId, int ventaId, CancellationToken ct)
    {
        var factura = await db.FacturasArca.AsNoTracking().FirstOrDefaultAsync(x => x.SucursalId == sucursalId && x.VentaId == ventaId, ct);
        return factura is null ? null : From(factura);
    }

    public async Task<(FacturaArcaResultado? Factura, string? Error)> EmitirAsync(int sucursalId, int ventaId, CondicionIva receptor, string? documento, CancellationToken ct)
    {
        if (sucursalId < 1 || ventaId < 1 || !Enum.IsDefined(receptor)) return (null, "Datos de facturación inválidos.");
        
        // Cargar sucursal para obtener condición IVA del emisor, punto de venta y CUIT propios
        var sucursal = await db.Sucursales.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sucursalId, ct);
        if (sucursal is null) return (null, "Sucursal inexistente.");
        
        var config = await configs.ObtenerAsync(sucursalId, ct);
        var venta = await db.Ventas.Include(x => x.Cliente).Include(x => x.Detalles).ThenInclude(x => x.Producto)
            .FirstOrDefaultAsync(x => x.SucursalId == sucursalId && x.Id == ventaId, ct);
        if (venta is null) return (null, "Venta inexistente.");
        var previous = await db.FacturasArca.FirstOrDefaultAsync(x => x.SucursalId == sucursalId && x.VentaId == ventaId, ct);
        if (previous is not null && previous.Estado == EstadoFacturaArca.Autorizada && previous.Cae > 0) return (From(previous), null);

        var cuitReceptor = new string((documento ?? venta.Cliente?.Documento ?? "").Where(char.IsDigit).ToArray());
        
        // Condición IVA del emisor (desde Sucursal.CondicionIva)
        var emisorCondicion = ParseCondicionIva(sucursal.CondicionIva);
        
        // CUIT emisor: Sucursal.CuitArca si está cargado, si no la config del proceso
        var cuitEmisor = Digits(sucursal.CuitArca ?? config.Cuit);
        
        // Punto de venta: Sucursal.PuntoVentaArca (fallback a config.PuntoVenta si es 0/null; validar 1..99999)
        var puntoVenta = sucursal.PuntoVentaArca > 0 ? sucursal.PuntoVentaArca : config.PuntoVenta;
        if (puntoVenta is < 1 or > 99999) return (null, "Punto de venta inválido (debe ser 1..99999).");
        
        // Tipo de comprobante según EMISOR y receptor
        var tipo = ElegirTipo(emisorCondicion, receptor);
        
        var docTipo = receptor is CondicionIva.ResponsableInscripto or CondicionIva.Monotributista ? 80 : (cuitReceptor.Length == 11 ? 80 : cuitReceptor.Length == 8 ? 96 : 99);
        var docNro = long.TryParse(cuitReceptor, out var doc) ? doc : 0;
        if (docTipo != 99 && (cuitReceptor.Length is < 7 or > 11 || docNro <= 0)) return (null, "Documento del receptor inválido.");

        // Cálculo de importes según tipo de comprobante
        // Factura C (tipo 11): ImpNeto = ImpTotal, ImpIVA = 0, sin AlicIva
        // Facturas A/B: cálculo normal con IVA discriminado
        var (neto, ivaTotal, alicuotas, opEx, totConc) = CalcularImportes(venta, receptor, tipo);
        
        // Mapeo CondicionIva (interno) -> CondicionIVAReceptorId (ARCA 1-6)
        var condicionIvaReceptor = receptor switch
        {
            CondicionIva.ResponsableInscripto => 1,
            CondicionIva.Monotributista => 2,
            CondicionIva.Exento => 3,
            CondicionIva.ConsumidorFinal => 4,
            CondicionIva.NoResponsable => 5,
            _ => throw new ArgumentOutOfRangeException(nameof(receptor))
        };
        
        // Concepto: 1=Productos (por defecto). Extensible si la venta tiene servicios.
        const int concepto = 1;
        // Tributos (ImpTrib): 0 por defecto. Extensible si se agregan percepciones/retenciones municipales.
        const decimal trib = 0m;

        var reservedNumber = previous?.NumeroComprobante ?? 0;
        if (reservedNumber == 0)
        {
            var latest = await arca.ObtenerUltimoAutorizadoAsync(config, tipo, ct);
            reservedNumber = checked(latest + 1);
            previous = new FacturaArca { SucursalId = sucursalId, VentaId = ventaId, PuntoVenta = puntoVenta, NumeroComprobante = reservedNumber, Tipo = (ComprobanteTipo)tipo, Estado = EstadoFacturaArca.Pendiente, Cae = 0, VencimientoCae = DateTime.MinValue };
            db.FacturasArca.Add(previous); await db.SaveChangesAsync(ct);
        }
        else
        {
            // Reconciliar siempre antes de reintentar: la respuesta anterior pudo haberse perdido luego de autorizar.
            var state = await arca.ConsultarComprobanteAsync(config, tipo, reservedNumber, ct);
            if (state.Existe && state.Cae.HasValue)
            {
                previous!.Cae = state.Cae.Value; previous.VencimientoCae = state.Vencimiento ?? DateTime.UtcNow.AddDays(10); previous.Estado = EstadoFacturaArca.Autorizada; await db.SaveChangesAsync(ct); return (From(previous), null);
            }
            var latest = await arca.ObtenerUltimoAutorizadoAsync(config, tipo, ct);
            if (latest >= reservedNumber) return (From(previous!), "ARCA avanzó el número pero no se pudo recuperar el CAE; requiere conciliación manual.");
            previous!.Estado = EstadoFacturaArca.Pendiente; previous.Observaciones = null;
        }
        try
        {
            var request = new ComprobanteSolicitud(long.Parse(cuitEmisor), puntoVenta, tipo, reservedNumber, docNro, docTipo, concepto, condicionIvaReceptor, neto, opEx, totConc, ivaTotal, trib, venta.Total, alicuotas, venta.Fecha);
            previous!.XmlRequest = $"tipo={tipo}; pv={puntoVenta}; numero={reservedNumber}; neto={neto:0.00}; iva={ivaTotal:0.00}; total={venta.Total:0.00}; receptor={docTipo}:{docNro}; emisor={emisorCondicion}";
            var authorized = await arca.SolicitarCaeAsync(config, request, ct);
            if (!authorized.Autorizado)
            {
                previous.Estado = EstadoFacturaArca.Rechazada; previous.Observaciones = authorized.Observaciones ?? "ARCA rechazó el comprobante."; previous.XmlResponse = "RECHAZADA:" + previous.Observaciones; await db.SaveChangesAsync(ct); return (From(previous), previous.Observaciones);
            }
            previous.XmlResponse = authorized.RawResponse; previous.Cae = authorized.Cae; previous.VencimientoCae = authorized.Vencimiento; previous.Autorizada = DateTime.UtcNow; previous.Estado = EstadoFacturaArca.Autorizada; previous.Observaciones = null;
            await db.SaveChangesAsync(ct); return (From(previous), null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            previous!.Estado = EstadoFacturaArca.Pendiente; previous.Observaciones = "Pendiente de conciliación ARCA"; previous.XmlResponse = "PENDIENTE:" + ex.GetType().Name; await db.SaveChangesAsync(ct);
            return (From(previous), "ARCA no respondió; la factura quedó pendiente para conciliación y reintento idempotente.");
        }
    }

    /// <summary>
    /// Determina el tipo de comprobante según la condición IVA del EMISOR y del RECEPTOR.
    /// Emisor ResponsableInscripto → Factura A (1) si receptor RI, Factura B (6) si no.
    /// Emisor Monotributista o Exento → Factura C (11) siempre.
    /// Para notas de crédito: NC A=3, NC B=8, NC C=13 (misma lógica).
    /// </summary>
    private static int ElegirTipo(CondicionIva emisor, CondicionIva receptor)
    {
        // Emisor Monotributista o Exento → siempre Factura C (11)
        if (emisor is CondicionIva.Monotributista or CondicionIva.Exento)
            return 11; // Factura C
        
        // Emisor ResponsableInscripto
        return receptor == CondicionIva.ResponsableInscripto ? 1 : 6; // Factura A : Factura B
    }

    /// <summary>
    /// Calcula los importes según el tipo de comprobante.
    /// Factura C (11): Neto = Total, IVA = 0, sin alícuotas, OpEx = 0, TotConc = 0.
    /// Facturas A (1) / B (6): cálculo normal con IVA discriminado.
    /// </summary>
    private static (decimal Neto, decimal Iva, IReadOnlyList<AlicuotaIva> Alicuotas, decimal OpEx, decimal TotConc) 
        CalcularImportes(Venta venta, CondicionIva receptor, int tipo)
    {
        // Factura C: sin IVA discriminado, neto = total
        if (tipo == 11) // Factura C
        {
            return (venta.Total, 0m, Array.Empty<AlicuotaIva>(), 0m, 0m);
        }

        // Facturas A y B: cálculo normal con IVA
        var groups = venta.Detalles
            .GroupBy(x => receptor == CondicionIva.ResponsableInscripto ? x.AlicuotaIva : 0m)
            .Select(g => (Porcentaje: g.Key, Peso: g.Sum(d => Math.Max(0, d.Subtotal))))
            .ToArray();
        
        var rates = ArcaIva.Calcular(venta.Total, groups);
        var neto = rates.Sum(x => x.Neto);
        var ivaTotal = rates.Sum(x => x.Importe);
        
        // Para factura B, el receptor no discrimina IVA pero el emisor sí lo declara
        // ARCA espera el desglose de IVA en ambas (A y B), pero en B el receptor es CF/Monotributista/Exento
        return (neto, ivaTotal, rates, 0m, 0m);
    }

    private static CondicionIva ParseCondicionIva(string? value)
    {
        return value?.Trim() switch
        {
            "ResponsableInscripto" => CondicionIva.ResponsableInscripto,
            "Monotributista" => CondicionIva.Monotributista,
            "Exento" => CondicionIva.Exento,
            "ConsumidorFinal" => CondicionIva.ConsumidorFinal,
            "NoResponsable" => CondicionIva.NoResponsable,
            _ => CondicionIva.ResponsableInscripto // default seguro
        };
    }

    private static string Digits(string value) => new(value.Where(char.IsDigit).ToArray());
    
    private static FacturaArcaResultado From(FacturaArca f) => new(f.VentaId,
        f.Estado,
        (int)f.Tipo, f.PuntoVenta, f.NumeroComprobante, f.Cae > 0 ? f.Cae : null, f.Cae > 0 ? f.VencimientoCae : null,
        f.Observaciones);
}
