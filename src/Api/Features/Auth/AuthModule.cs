using System.Security.Claims;
using System.Security.Cryptography;
using System.IdentityModel.Tokens.Jwt;
using Ecommerce.Api.Common;
using Ecommerce.Api.Security;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using OtpNet;

namespace Ecommerce.Api.Features.Auth;

public sealed record LoginRequest(string Email, string Password, string? TotpCode = null, bool RememberMe = false);
public sealed record RefreshRequest(string RefreshToken);
public sealed record LogoutRequest(string RefreshToken);
public sealed record VerifyTotpRequest(string Code, string? Email = null, string? Password = null);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record TokenResponse(string AccessToken, string RefreshToken, int ExpiresIn, bool Requires2FA = false, TotpSetup? TotpSetup = null);
public sealed record TotpSetup(string Secret, string QrCodeUrl, string ManualEntryKey);

public sealed class AuthModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth").WithTags("Auth");
        group.MapPost("/login", Login).AllowAnonymous().RequireRateLimiting("auth-login").WithName("Auth_Login");
        group.MapPost("/refresh", Refresh).AllowAnonymous().WithName("Auth_Refresh");
        group.MapPost("/logout", Logout).AllowAnonymous().WithName("Auth_Logout");
        group.MapPost("/2fa/setup", SetupTotp).RequireAuthorization().WithName("Auth_2faSetup");
        group.MapPost("/2fa/verify", VerifyTotp).AllowAnonymous().WithName("Auth_2faVerify");
        group.MapGet("/me", Me).RequireAuthorization().WithName("Auth_Me");
        group.MapPost("/change-password", ChangePassword).RequireAuthorization().WithName("Auth_ChangePassword");
    }

    private static async Task<IResult> Login(LoginRequest req, AppDbContext db, PasswordHasher hasher, AuthOperations auth, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Email) || req.Email.Length > 254 || string.IsNullOrWhiteSpace(req.Password)) return ApiProblemDetails.Validation("Email y contraseña son obligatorios.");
        var email = req.Email.Trim().ToLowerInvariant();
        var user = await db.Usuarios.IgnoreQueryFilters().Include(u => u.TotpSecret).FirstOrDefaultAsync(u => u.Email.ToLower() == email && u.Activo, ct);
        if (user is null || !hasher.Verify(req.Password, user.PasswordHash)) return Unauthorized();
        var requireTotp = user.Rol is RolTipo.Admin or RolTipo.SuperAdmin || user.Requiere2FA;
        if (requireTotp && user.TotpSecret?.Verificado != true)
        {
            var setup = await auth.Setup(user, ct);
            return Results.Ok(new TokenResponse("", "", 0, true, setup));
        }
        if (requireTotp && string.IsNullOrWhiteSpace(req.TotpCode)) return Results.Ok(new TokenResponse("", "", 0, true));
        if (requireTotp && (string.IsNullOrWhiteSpace(req.TotpCode) || !auth.VerifyCode(user.TotpSecret!.SecretBase32, req.TotpCode, user.TotpSecret.VentanaPermitida))) return Unauthorized();
        return Results.Ok(await auth.Issue(user, req.RememberMe, ct));
    }

    private static async Task<IResult> Refresh(RefreshRequest req, AuthOperations auth, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.RefreshToken)) return ApiProblemDetails.Validation("Refresh token obligatorio.");
        var result = await auth.Refresh(req.RefreshToken, ct);
        return result is null ? Unauthorized() : Results.Ok(result);
    }

    private static async Task<IResult> Logout(LogoutRequest req, AuthOperations auth, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.RefreshToken)) return ApiProblemDetails.Validation("Refresh token obligatorio.");
        await auth.Logout(req.RefreshToken, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> SetupTotp(ClaimsPrincipal principal, AuthOperations auth, CancellationToken ct)
    {
        var user = await auth.FindUser(principal, ct);
        return user is null ? Unauthorized() : Results.Ok(await auth.Setup(user, ct));
    }

    // Alta inicial del 2FA: el login todavía no entregó tokens, así que se acepta email + contraseña + código.
    // Con sesión iniciada (token) sigue valiendo como antes.
    private static async Task<IResult> VerifyTotp(VerifyTotpRequest req, ClaimsPrincipal principal, AppDbContext db, PasswordHasher hasher, AuthOperations auth, CancellationToken ct)
    {
        if (req.Code is not { Length: 6 } || !req.Code.All(char.IsDigit)) return ApiProblemDetails.Validation("El código debe tener seis dígitos.");
        Usuario? user;
        var conSesion = principal.Identity?.IsAuthenticated == true;
        if (conSesion) user = await auth.FindUser(principal, ct);
        else
        {
            if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password)) return Unauthorized();
            var email = req.Email.Trim().ToLowerInvariant();
            user = await db.Usuarios.IgnoreQueryFilters().Include(u => u.TotpSecret).FirstOrDefaultAsync(u => u.Email.ToLower() == email && u.Activo, ct);
            if (user is null || !hasher.Verify(req.Password, user.PasswordHash)) return Unauthorized();
        }

        if (user is null || user.TotpSecret is null || !auth.VerifyCode(user.TotpSecret.SecretBase32, req.Code, user.TotpSecret.VentanaPermitida)) return Unauthorized();
        user.TotpSecret.Verificado = true; user.TotpSecret.VerificadoEn = DateTime.UtcNow;
        await auth.Save(ct);
        return conSesion ? Results.Ok(new { message = "2FA activado correctamente." }) : Results.Ok(await auth.Issue(user, false, ct));
    }

    private static async Task<IResult> Me(ClaimsPrincipal principal, AuthOperations auth, CancellationToken ct)
    {
        var user = await auth.FindUser(principal, ct);
        return user is null ? Unauthorized() : Results.Ok(new { user.Id, user.EmpresaId, user.SucursalId, user.Email, user.NombreCompleto, rol = user.Rol.ToString(), user.Activo, user.Requiere2FA });
    }

    private static async Task<IResult> ChangePassword(ChangePasswordRequest req, ClaimsPrincipal principal, AuthOperations auth, PasswordHasher hasher, CancellationToken ct)
    {
        if (req.NewPassword is null || req.NewPassword.Length < 12 || req.NewPassword.Length > 256) return ApiProblemDetails.Validation("La nueva contraseña debe tener entre 12 y 256 caracteres.");
        var user = await auth.FindUser(principal, ct);
        if (user is null || !hasher.Verify(req.CurrentPassword ?? "", user.PasswordHash)) return Unauthorized();
        user.PasswordHash = hasher.Hash(req.NewPassword);
        await auth.Save(ct);
        return Results.NoContent();
    }

    private static IResult Unauthorized() => Results.Problem(statusCode: 401, title: "No autorizado", detail: "Credenciales inválidas o sesión no válida.", type: "https://httpstatuses.com/401");
}

public sealed class AuthOperations(AppDbContext db, JwtTokenService jwt, IConfiguration configuration)
{
    public async Task<Usuario?> FindUser(ClaimsPrincipal principal, CancellationToken ct)
    {
        if (!int.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return null;
        return await db.Usuarios.IgnoreQueryFilters().Include(u => u.TotpSecret).FirstOrDefaultAsync(u => u.Id == id && u.Activo, ct);
    }

    public async Task<TokenResponse> Issue(Usuario user, bool remember, CancellationToken ct)
    {
        var family = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var raw = CreateRefresh(family);
        db.RefreshTokens.Add(new RefreshToken { UsuarioId = user.Id, Usuario = user, TokenHash = Hash(raw), JwtId = family, Expira = DateTime.UtcNow.AddDays(30) });
        user.UltimoLogin = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return new TokenResponse(jwt.Create(user, Permisos.ForRole(user.Rol)), raw, 900);
    }

    public async Task<TokenResponse?> Refresh(string raw, CancellationToken ct)
    {
        var token = await db.RefreshTokens.IgnoreQueryFilters().Include(x => x.Usuario).ThenInclude(x => x.TotpSecret).FirstOrDefaultAsync(x => x.TokenHash == Hash(raw), ct);
        if (token is null) return null;
        if (token.Revocado is not null)
        {
            var family = await db.RefreshTokens.IgnoreQueryFilters().Where(x => x.JwtId == token.JwtId).ToListAsync(ct);
            foreach (var item in family) item.Revocado ??= DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return null;
        }
        if (token.Expira <= DateTime.UtcNow || !token.Usuario.Activo) return null;
        var replacement = CreateRefresh(ExtractFamily(raw));
        var hash = Hash(replacement);
        token.Revocado = DateTime.UtcNow; token.ReemplazadoPor = hash;
        db.RefreshTokens.Add(new RefreshToken { UsuarioId = token.UsuarioId, SucursalId = token.SucursalId, Usuario = token.Usuario, TokenHash = hash, JwtId = token.JwtId, Expira = DateTime.UtcNow.AddDays(30) });
        await db.SaveChangesAsync(ct);
        return new TokenResponse(jwt.Create(token.Usuario, Permisos.ForRole(token.Usuario.Rol)), replacement, 900);
    }

    public async Task Logout(string raw, CancellationToken ct)
    {
        var token = await db.RefreshTokens.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.TokenHash == Hash(raw), ct);
        if (token is not null && token.Revocado is null) { token.Revocado = DateTime.UtcNow; await db.SaveChangesAsync(ct); }
    }

    public async Task<TotpSetup> Setup(Usuario user, CancellationToken ct)
    {
        var record = user.TotpSecret;
        if (record is null)
        {
            var secret = KeyGeneration.GenerateRandomKey(20);
            record = new TotpSecret { UsuarioId = user.Id, Usuario = user, SucursalId = user.SucursalId ?? 0, SecretBase32 = Base32Encoding.ToString(secret) };
            db.TotpSecrets.Add(record);
            await db.SaveChangesAsync(ct);
        }
        var issuer = Uri.EscapeDataString(configuration["Totp:Issuer"] ?? "Ecommerce Enlatado");
        var account = Uri.EscapeDataString(user.Email);
        var uri = $"otpauth://totp/{issuer}:{account}?secret={record.SecretBase32}&issuer={issuer}&digits=6&period=30";
        return new TotpSetup(record.SecretBase32, uri, record.SecretBase32);
    }

    public bool VerifyCode(string secret, string code, int window) =>
        long.TryParse(code, out _) && new Totp(Base32Encoding.ToBytes(secret), step: 30, totpSize: 6).VerifyTotp(code, out _, new VerificationWindow(Math.Clamp(window, 0, 5), Math.Clamp(window, 0, 5)));

    public Task Save(CancellationToken ct) => db.SaveChangesAsync(ct);
    private static string CreateRefresh(string family) => $"{family}.{Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).Replace('+', '-').Replace('/', '_').TrimEnd('=')}";
    private static string ExtractFamily(string raw) => raw.Split('.', 2)[0];
    private static string Hash(string raw) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
}
