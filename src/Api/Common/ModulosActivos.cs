namespace Ecommerce.Api.Common;

using Microsoft.Extensions.Configuration;

/// <summary>
/// Interruptores de módulos: "Modulos:Desactivados" = lista de features a apagar (ej. ["Arca","Compras"]).
/// El módulo apagado no registra sus endpoints. Auth no se puede apagar. Las tablas quedan, vacías.
/// </summary>
public static class ModulosActivos
{
    private static readonly string[] Obligatorios = ["Auth"];

    public static string[] Desactivados(IConfiguration config) =>
        config.GetSection("Modulos:Desactivados").Get<string[]>() ?? [];

    public static bool EstaActivo(Type modulo, IConfiguration config)
    {
        var feature = modulo.Namespace?.Split('.').LastOrDefault();
        if (feature is null || Obligatorios.Contains(feature, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        var apagados = Desactivados(config);
        return !apagados.Contains(feature, StringComparer.OrdinalIgnoreCase);
    }
}
