using Microsoft.Extensions.Options;

namespace Ecommerce.Api.Services.Notificaciones;

/// <summary>
/// Opciones de configuración para Web Push VAPID (p7e).
/// Las claves se leen desde archivos (Docker secrets) para no guardar secretos en configuración.
/// RFC 8292: https://datatracker.ietf.org/doc/html/rfc8292
/// </summary>
public sealed class VapidOptions
{
    public const string SectionName = "Vapid";

    /// <summary>
    /// Subject para el JWT VAPID (mailto: o https://). Requerido por RFC 8292.
    /// Ej: "mailto:admin@tudominio.com"
    /// </summary>
    public string Subject { get; init; } = "mailto:admin@localhost";

    /// <summary>
    /// Ruta al archivo con la clave privada VAPID (ECDSA P-256, base64url sin padding, 32 bytes).
    /// Se monta como Docker secret en /run/secrets/vapid_private_key
    /// </summary>
    public string? PrivateKeyFile { get; init; }

    /// <summary>
    /// Ruta al archivo con la clave pública VAPID (base64url sin padding, punto no comprimido 65 bytes: 0x04 + X + Y).
    /// Se monta como Docker secret en /run/secrets/vapid_public_key
    /// </summary>
    public string? PublicKeyFile { get; init; }

    /// <summary>
    /// Clave privada en memoria (se carga desde PrivateKeyFile al iniciar).
    /// </summary>
    public byte[]? PrivateKeyBytes { get; private set; }

    /// <summary>
    /// Clave pública en memoria (se carga desde PublicKeyFile al iniciar).
    /// </summary>
    public byte[]? PublicKeyBytes { get; private set; }

    /// <summary>
    /// Clave pública en base64url (para enviar al frontend en el endpoint GET /vapid-public-key).
    /// </summary>
    public string? PublicKeyBase64Url { get; private set; }

    /// <summary>
    /// Valida y carga las claves desde los archivos.
    /// Lanza InvalidOperationException si faltan archivos o tienen formato inválido.
    /// </summary>
    public void LoadKeys()
    {
        if (string.IsNullOrWhiteSpace(PrivateKeyFile) || !File.Exists(PrivateKeyFile))
            throw new InvalidOperationException($"Archivo de clave privada VAPID no encontrado: {PrivateKeyFile}");

        if (string.IsNullOrWhiteSpace(PublicKeyFile) || !File.Exists(PublicKeyFile))
            throw new InvalidOperationException($"Archivo de clave pública VAPID no encontrado: {PublicKeyFile}");

        var privB64Url = File.ReadAllText(PrivateKeyFile).Trim();
        var pubB64Url = File.ReadAllText(PublicKeyFile).Trim();

        // Validar base64url y convertir a bytes
        PrivateKeyBytes = Base64UrlDecode(privB64Url);
        PublicKeyBytes = Base64UrlDecode(pubB64Url);
        PublicKeyBase64Url = pubB64Url;

        // Validar longitudes esperadas
        if (PrivateKeyBytes.Length != 32)
            throw new InvalidOperationException($"Clave privada VAPID inválida: se esperaban 32 bytes, se got {PrivateKeyBytes.Length}");

        if (PublicKeyBytes.Length != 65 || PublicKeyBytes[0] != 0x04)
            throw new InvalidOperationException($"Clave pública VAPID inválida: se esperaba punto no comprimido 65 bytes (0x04 + X + Y), se got {PublicKeyBytes.Length} bytes");
    }

    private static byte[] Base64UrlDecode(string input)
    {
        // base64url -> base64 estándar
        var base64 = input.Replace('-', '+').Replace('_', '/');
        // Padding
        switch (base64.Length % 4)
        {
            case 2: base64 += "=="; break;
            case 3: base64 += "="; break;
        }
        return Convert.FromBase64String(base64);
    }
}

/// <summary>
/// Validador de opciones VAPID que carga las claves al iniciar (IValidateOptions).
/// </summary>
public sealed class VapidOptionsValidator : IValidateOptions<VapidOptions>
{
    public ValidateOptionsResult Validate(string? name, VapidOptions options)
    {
        try
        {
            options.LoadKeys();
            return ValidateOptionsResult.Success;
        }
        catch (Exception ex)
        {
            return ValidateOptionsResult.Fail($"VAPID configuration invalid: {ex.Message}");
        }
    }
}