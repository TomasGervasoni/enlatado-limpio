using System.Globalization;

namespace Ecommerce.Api.Services.Pagos;

/// <summary>
/// Arma y lee la referencia que mandamos a los proveedores de pago (external_reference en MercadoPago).
/// Formato: "venta-{ventaId}-suc-{sucursalId}-{código}".
/// - La arma SIEMPRE el servidor: el navegador no puede elegirla.
/// - Lleva la sucursal porque el webhook llega sin usuario logueado y la base usa RLS por sucursal.
/// - El código al final la hace única aunque una venta tenga varios intentos de pago.
/// </summary>
public static class ReferenciaPago
{
    public static string Crear(int ventaId, int sucursalId)
    {
        var codigo = Guid.NewGuid().ToString("N")[..12];
        return string.Create(CultureInfo.InvariantCulture, $"venta-{ventaId}-suc-{sucursalId}-{codigo}");
    }

    public static bool TryParse(string? referencia, out int ventaId, out int sucursalId)
    {
        ventaId = 0;
        sucursalId = 0;
        if (string.IsNullOrWhiteSpace(referencia)) return false;

        var partes = referencia.Split('-');
        return partes.Length == 5
            && partes[0] == "venta"
            && partes[2] == "suc"
            && int.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out ventaId) && ventaId > 0
            && int.TryParse(partes[3], NumberStyles.None, CultureInfo.InvariantCulture, out sucursalId) && sucursalId > 0
            && partes[4].Length == 12;
    }
}
