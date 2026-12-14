using System.Text.Json;
using Ecommerce.Api.Security;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Api.Cli;

/// <summary>
/// Comando CLI para crear el primer usuario administrador de forma segura.
/// 
/// Uso: dotnet Api.dll crear-admin
/// 
/// Variables de entorno requeridas:
/// - ADMIN_EMAIL: email del administrador
/// - ADMIN_PASSWORD_FILE: ruta a archivo con la contraseña (secret)
/// - ADMIN_SUCURSAL_ID: ID de la sucursal (opcional, default: 1)
/// - ADMIN_NOMBRE_COMPLETO: nombre completo (opcional, default: "Administrador")
/// 
/// El comando es idempotente: si ya existe un usuario con ese email, avisa y sale con código 0.
/// Usa el mismo PasswordHasher (Argon2id) que el login.
/// El rol asignado es Admin (según Permissions.cs).
/// </summary>
public static class CrearAdminCommand
{
    public static async Task<int> ExecuteAsync(string[] args, IServiceProvider services, ILogger logger)
    {
        if (args.Length == 0 || args[0] != "crear-admin")
        {
            return -1; // No es nuestro comando
        }

        logger.LogInformation("Ejecutando comando crear-admin...");

        // Leer variables de entorno
        var email = Environment.GetEnvironmentVariable("ADMIN_EMAIL");
        var passwordFile = Environment.GetEnvironmentVariable("ADMIN_PASSWORD_FILE");
        var sucursalIdStr = Environment.GetEnvironmentVariable("ADMIN_SUCURSAL_ID") ?? "1";
        var nombreCompleto = Environment.GetEnvironmentVariable("ADMIN_NOMBRE_COMPLETO") ?? "Administrador";

        // Validaciones
        if (string.IsNullOrWhiteSpace(email))
        {
            logger.LogError("ADMIN_EMAIL no está configurado");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(passwordFile))
        {
            logger.LogError("ADMIN_PASSWORD_FILE no está configurado");
            return 1;
        }

        if (!File.Exists(passwordFile))
        {
            logger.LogError("Archivo de contraseña no encontrado: {Path}", passwordFile);
            return 1;
        }

        if (!int.TryParse(sucursalIdStr, out var sucursalId) || sucursalId <= 0)
        {
            logger.LogError("ADMIN_SUCURSAL_ID inválido: {Valor}", sucursalIdStr);
            return 1;
        }

        // Leer contraseña del archivo (secret)
        string password;
        try
        {
            password = await File.ReadAllTextAsync(passwordFile);
            password = password.TrimEnd('\n', '\r');
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error leyendo archivo de contraseña: {Path}", passwordFile);
            return 1;
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogError("Contraseña vacía en archivo: {Path}", passwordFile);
            return 1;
        }

        if (password.Length < 12)
        {
            logger.LogError("La contraseña debe tener al menos 12 caracteres");
            return 1;
        }

        // Normalizar email
        email = email.Trim().ToLowerInvariant();

        // Obtener servicios necesarios
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();

        // Verificar si ya existe usuario con ese email (idempotente)
        var existingUser = await db.Usuarios
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email);

        if (existingUser is not null)
        {
            logger.LogInformation("Usuario con email {Email} ya existe (ID: {Id}). No se crea duplicado.", email, existingUser.Id);
            Console.WriteLine($"Usuario {email} ya existe (ID: {existingUser.Id}). Operación idempotente: salida 0.");
            return 0;
        }

        // Verificar que la sucursal existe
        var sucursal = await db.Sucursales
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.Id == sucursalId);

        if (sucursal is null)
        {
            logger.LogError("Sucursal {SucursalId} no encontrada", sucursalId);
            return 1;
        }

        // Verificar que la empresa de la sucursal existe
        var empresa = await db.Empresas
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.Id == sucursal.EmpresaId);

        if (empresa is null)
        {
            logger.LogError("Empresa {EmpresaId} de la sucursal no encontrada", sucursal.EmpresaId);
            return 1;
        }

        // Hashear contraseña con el MISMO hasher que usa el login (Argon2id)
        var passwordHash = hasher.Hash(password);

        // Crear usuario administrador
        var admin = new Usuario
        {
            EmpresaId = empresa.Id,
            SucursalId = sucursalId,
            Email = email,
            PasswordHash = passwordHash,
            NombreCompleto = nombreCompleto,
            Rol = RolTipo.Admin,
            Activo = true,
            Requiere2FA = true, // Admin requiere 2FA obligatorio según AuthModule.Login
            Creado = DateTime.UtcNow
        };

        db.Usuarios.Add(admin);
        await db.SaveChangesAsync();

        logger.LogInformation("Usuario administrador creado: {Email} (ID: {Id}, Sucursal: {SucursalId}, Rol: Admin)", email, admin.Id, sucursalId);
        
        Console.WriteLine($"Usuario administrador creado exitosamente:");
        Console.WriteLine($"  Email: {email}");
        Console.WriteLine($"  ID: {admin.Id}");
        Console.WriteLine($"  Sucursal: {sucursal.Nombre} (ID: {sucursalId})");
        Console.WriteLine($"  Rol: Admin");
        Console.WriteLine($"  Requiere 2FA: Sí (se configurará en el primer login)");
        Console.WriteLine($"  Contraseña: almacenada en {passwordFile} (no se muestra por seguridad)");

        // Documentar cómo activar 2FA en el primer login
        Console.WriteLine();
        Console.WriteLine("--- PRIMER LOGIN Y 2FA ---");
        Console.WriteLine("Al hacer login por primera vez con este usuario:");
        Console.WriteLine("1. POST /api/v1/auth/login con email y contraseña");
        Console.WriteLine("2. Como el usuario es Admin y Requiere2FA=true, la respuesta será 200 OK con:");
        Console.WriteLine("   { accessToken: \"\", refreshToken: \"\", expiresIn: 0, requires2FA: true, totpSetup: {...} }");
        Console.WriteLine("3. Usar el totpSetup (secret, qrCodeUrl, manualEntryKey) para configurar app autenticadora");
        Console.WriteLine("4. POST /api/v1/auth/2fa/verify con el código de 6 dígitos");
        Console.WriteLine("5. Luego login normal con email, password y totpCode");

        return 0;
    }
}