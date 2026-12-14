namespace Ecommerce.Api.Common;

public static class BasicValidation
{
    public static string? Required(string? value, string field, int maxLength = 200)
        => string.IsNullOrWhiteSpace(value) ? $"{field} es obligatorio." : value.Length > maxLength ? $"{field} supera {maxLength} caracteres." : null;

    public static string? NonNegative(decimal value, string field)
        => value < 0 ? $"{field} no puede ser negativo." : null;
}
