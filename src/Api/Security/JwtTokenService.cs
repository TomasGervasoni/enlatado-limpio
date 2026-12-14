using System.Security.Claims;
using System.Security.Cryptography;
using Ecommerce.Domain.Entities;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;

namespace Ecommerce.Api.Security;

public sealed class JwtTokenService
{
    private readonly RSA _rsa;
    private readonly string _issuer;
    private readonly string _audience;
    public JwtTokenService(IConfiguration configuration, IHostEnvironment environment, ILogger<JwtTokenService> logger)
    {
        _issuer = configuration["Jwt:Issuer"] ?? "EcommerceEnlatado";
        _audience = configuration["Jwt:Audience"] ?? "EcommerceEnlatado";
        var pem = configuration["Jwt:PrivateKeyPem"];
        var file = configuration["Jwt:PrivateKeyPath"];
        if (string.IsNullOrWhiteSpace(pem) && !string.IsNullOrWhiteSpace(file)) pem = File.ReadAllText(file);
        _rsa = RSA.Create();
        if (!string.IsNullOrWhiteSpace(pem)) _rsa.ImportFromPem(pem);
        else if (environment.IsDevelopment()) { _rsa.KeySize = 3072; logger.LogWarning("Jwt:PrivateKeyPem/Path no está configurada; se generó una clave efímera para Development."); }
        else throw new InvalidOperationException("Debe configurarse Jwt:PrivateKeyPem o Jwt:PrivateKeyPath fuera de Development.");
    }

    public string Create(Usuario user, IEnumerable<string> permissions)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Role, user.Rol.ToString()),
            new("role", user.Rol.ToString()),
            new("sucursal_id", user.SucursalId?.ToString() ?? ""),
            new("empresa_id", user.EmpresaId.ToString())
        };
        claims.AddRange(permissions.Select(p => new Claim("perm", p)));
        var creds = new SigningCredentials(new RsaSecurityKey(_rsa), SecurityAlgorithms.RsaSha256);
        var token = new JwtSecurityToken(_issuer, _audience, claims, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(15), creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public TokenValidationParameters ValidationParameters() => new()
    {
        ValidateIssuer = true, ValidIssuer = _issuer, ValidateAudience = true, ValidAudience = _audience,
        ValidateIssuerSigningKey = true, IssuerSigningKey = new RsaSecurityKey(_rsa),
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30), RoleClaimType = ClaimTypes.Role,
        NameClaimType = JwtRegisteredClaimNames.Sub
    };
}
