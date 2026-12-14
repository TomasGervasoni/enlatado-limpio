using System.Text.Json;
using Ecommerce.Api.Security;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Api.Cli;

/// <summary>
/// Comando CLI genérico para crear usuarios de forma segura.
/// 
/// Uso: dotnet Api.dll crear-usuario
/// 
/// Variables de entorno requeridas:
/// - USUARIO_EMAIL: email del usuario
/// - USUARIO_PASSWORD_FILE: ruta a archivo con la contraseña (secret)
/// - USUARIO_SUCURSAL_ID: ID de la sucursal (requerido)
/// - USUARIO_ROL: Rol (Admin, Vendedor, Cajero, Contador, SuperAdmin)
/// - USUARIO_NOMBRE_COMPLETO: nombre completo (opcional)
/// - USUARIO_REQUIERE_2FA: true/false (opcional, default: true para Admin/SuperAdmin, false para otros)
/// - USUARIO_ACTIVO: true/false (opcional, default: true)
/// 
/// El comando es idempotente: si ya existe un usuario con ese email, avisa y sale con código 0.
/// Usa el mismo PasswordHasher (Argon2id) que el login.
/// </summary>
public static class CrearUsuarioCommand
{
    public static async Task<int> ExecuteAsync(string[] args, IServiceProvider services, ILogger logger)
    {
        if (args.Length == 0 || args[0] != "crear-usuario")
        {
            return -1; // No es nuestro comando
        }

        logger.LogInformation("Ejecutando comando crear-usuario...");

        // Leer variables de entorno
        var email = Environment.GetEnvironmentVariable("USUARIO_EMAIL");
        var passwordFile = Environment.GetEnvironmentVariable("USUARIO_PASSWORD_FILE");
        var sucursalIdStr = Environment.GetEnvironmentVariable("USUARIO_SUCURSAL_ID");
        var rolStr = Environment.GetEnvironmentVariable("USUARIO_ROL");
        var nombreCompleto = Environment.GetEnvironmentVariable("USUARIO_NOMBRE_COMPLETO");
        var requiere2FAStr = Environment.GetEnvironmentVariable("USUARIO_REQUIERE_2FA");
        var activoStr = Environment.GetEnvironmentVariable("USUARIO_ACTIVO");

        // Validaciones obligatorias
        if (string.IsNullOrWhiteSpace(email))
        {
            logger.LogError("USUARIO_EMAIL no está configurado");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(passwordFile))
        {
            logger.LogError("USUARIO_PASSWORD_FILE no está configurado");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(sucursalIdStr) || !int.TryParse(sucursalIdStr, out var sucursalId) || sucursalId <= 0)
        {
            logger.LogError("USUARIO_SUCURSAL_ID inválido o no configurado: {Valor}", sucursalIdStr);
            return 1;
        }

        if (string.IsNullOrWhiteSpace(rolStr) || !Enum.TryParse<RolTipo>(rolStr, true, out var rol))
        {
            logger.LogError("USUARIO_ROL inválido o no configurado. Valores válidos: Admin, Vendedor, Cajero, Contador, SuperAdmin. Recibido: {Valor}", rolStr);
            return 1;
        }

        if (!File.Exists(passwordFile))
        {
            logger.LogError("Archivo de contraseña no encontrado: {Path}", passwordFile);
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
        nombreCompleto ??= "Usuario " + rolStr;

        // Determinar Requiere2FA: default true para Admin/SuperAdmin, false para otros
        bool requiere2FA;
        if (string.IsNullOrWhiteSpace(requiere2FAStr) || !bool.TryParse(requiere2FAStr, out requiere2FA))
        {
            requiere2FA = rol == RolTipo.Admin || rol == RolTipo.SuperAdmin;
        }

        // Determinar Activo: default true
        bool activo = true;
        if (!string.IsNullOrWhiteSpace(activoStr) && bool.TryParse(activoStr, out var parsedActivo))
        {
            activo = parsedActivo;
        }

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

        // Crear usuario
        var usuario = new Usuario
        {
            EmpresaId = empresa.Id,
            SucursalId = sucursalId,
            Email = email,
            PasswordHash = passwordHash,
            NombreCompleto = nombreCompleto,
            Rol = rol,
            Activo = activo,
            Requiere2FA = requiere2FA,
            Creado = DateTime.UtcNow
        };

        db.Usuarios.Add(usuario);
        await db.SaveChangesAsync();

        logger.LogInformation("Usuario creado: {Email} (ID: {Id}, Sucursal: {SucursalId}, Rol: {Rol}, Requiere2FA: {Requiere2FA})", 
            email, usuario.Id, sucursalId, rol, requiere2FA);
        
        Console.WriteLine($"Usuario creado exitosamente:");
        Console.WriteLine($"  Email: {email}");
        Console.WriteLine($"  ID: {usuario.Id}");
        Console.WriteLine($"  Sucursal: {sucursal.Nombre} (ID: {sucursalId})");
        Console.WriteLine($"  Rol: {rol}");
        Console.WriteLine($"  Requiere 2FA: {(requiere2FA ? "Sí" : "No")}");
        Console.WriteLine($"  Activo: {(activo ? "Sí" : "No")}");
        Console.WriteLine($"  Contraseña: almacenada en {passwordFile} (no se muestra por seguridad)");

        if (requiere2FA)
        {
            Console.WriteLine();
            Console.WriteLine("--- PRIMER LOGIN Y 2FA ---");
            Console.WriteLine("Al hacer login por primera vez con este usuario:");
            Console.WriteLine("1. POST /api/v1/auth/login con email y contraseña");
            Console.WriteLine("2. Como Requiere2FA=true, la respuesta será 200 OK con:");
            Console.WriteLine("   { accessToken: \"\", refreshToken: \"\", expiresIn: 0, requires2FA: true, totpSetup: {...} }");
            Console.WriteLine("3. Usar el totpSetup (secret, qrCodeUrl, manualEntryKey) para configurar app autenticadora");
            Console.WriteLine("4. POST /api/v1/auth/2fa/verify con el código de 6 dígitos");
            Console.WriteLine("5. Luego login normal con email, password y totpCode");
        }

        return 0;
    }
}