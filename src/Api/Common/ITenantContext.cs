namespace Ecommerce.Api.Common;

public interface ITenantContext
{
    int SucursalId { get; }
}

public sealed class HttpTenantContext(IHttpContextAccessor accessor) : ITenantContext, Ecommerce.Data.ICurrentSucursal
{
    /// <summary>Clave de HttpContext.Items donde el webhook de pagos deja la sucursal ya verificada.</summary>
    public const string SucursalWebhookKey = "sucursal_webhook";

    public int SucursalId
    {
        get
        {
            var context = accessor.HttpContext;
            var claim = context?.User.FindFirst("sucursal_id")?.Value;
            if (string.IsNullOrWhiteSpace(claim) && context?.Items.TryGetValue("dev_sucursal_id", out var developmentId) == true)
                claim = developmentId?.ToString();
            // Webhook de pagos: lo fija el servidor después de validar la firma y consultar al proveedor.
            // Nunca sale de un header ni del body del pedido.
            if (string.IsNullOrWhiteSpace(claim) && context?.Items.TryGetValue(SucursalWebhookKey, out var webhookId) == true)
                claim = webhookId?.ToString();
            // Fallback SOLO para los comandos de consola (crear-admin, crear-usuario): ahí no hay HttpContext.
            // Antes también se usaba en pedidos HTTP sin login, y un pedido anónimo terminaba operando como esa sucursal.
            if (string.IsNullOrWhiteSpace(claim) && context is null)
            {
                claim = Environment.GetEnvironmentVariable("ADMIN_SUCURSAL_ID")
                     ?? Environment.GetEnvironmentVariable("USUARIO_SUCURSAL_ID");
            }
            return int.TryParse(claim, out var id) && id > 0 ? id : 0;
        }
    }

    // ICurrentSucursal implementation (same as SucursalId property)
    int Ecommerce.Data.ICurrentSucursal.SucursalId => SucursalId;
}
