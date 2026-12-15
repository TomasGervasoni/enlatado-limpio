using System.Reflection;
using System.Data.Common;
using System.Text.Json.Serialization;
using Ecommerce.Api.Cli;
using Ecommerce.Api.Common;
using Ecommerce.Data;
using Ecommerce.Api.Security;
using Ecommerce.Api.Services.Arca;
using Ecommerce.Api.Services.Barcodes;
using Ecommerce.Api.Services.Notificaciones;
using Ecommerce.Api.Services.Pagos;
using Ecommerce.Api.Services.Stock;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpContextAccessor();
// HttpTenantContext implementa tanto ITenantContext como ICurrentSucursal.
// Es SINGLETON a propósito: no tiene estado propio (solo lee el IHttpContextAccessor ambiente),
// y el TenantSessionInterceptor se cachea dentro de DbContextOptions (que vive toda la app).
// Si fuera scoped, el interceptor capturaría el ITenantContext del PRIMER scope que resuelva
// AppDbContext (por ej. un BackgroundService al arrancar) y quedaría "enganchado" a ese scope.
builder.Services.AddSingleton<HttpTenantContext>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<HttpTenantContext>());
builder.Services.AddScoped<ICurrentSucursal>(sp => sp.GetRequiredService<HttpTenantContext>());
builder.Services.AddHealthChecks();
builder.Services.AddAuthModule(builder.Configuration, builder.Environment);
builder.Services.AddArca();
builder.Services.AddScoped<ArcaBillingService>();
builder.Services.AddPagosServices(builder.Configuration);
builder.Services.Configure<StockOptions>(builder.Configuration.GetSection(StockOptions.SectionName));
builder.Services.AddScoped<StockService>();
builder.Services.AddHostedService<ReservaExpirationService>();
builder.Services.AddBarcodeServices(builder.Configuration);
builder.Services.AddNotificationServices(builder.Configuration);

// Configurar JSON para manejar ciclos en entidades (Venta -> Caja -> Ventas)
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
    options.SerializerOptions.MaxDepth = 128;
});

var connectionString = builder.Configuration.GetConnectionString("Ecommerce")
    ?? "Host=localhost;Database=ecommerce;Username=ecommerce";
builder.Services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString).EnableDynamicJson().Build());

// Registrar AppDbContext con factory para que el interceptor se cree por request (scope)
// y capture el ITenantContext correcto de esa request (claim sucursal_id del JWT)
DbContextOptions<AppDbContext>? cachedOptions = null;
builder.Services.AddScoped<AppDbContext>(sp =>
{
    var source = sp.GetRequiredService<NpgsqlDataSource>();
    var tenant = sp.GetRequiredService<ITenantContext>();
    var currentSucursal = sp.GetRequiredService<ICurrentSucursal>();
    var logger = sp.GetRequiredService<ILogger<TenantSessionInterceptor>>();
    if (cachedOptions == null)
    {
        cachedOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(source)
            .AddInterceptors(new TenantSessionInterceptor(tenant, logger))
            .Options;
    }
    return new AppDbContext(cachedOptions, currentSucursal);
});

var app = builder.Build();

// HTTPS: se activa con Seguridad:ForzarHttps=true cuando el hosting ya tiene certificado (ver guía de entrega).
if (app.Configuration.GetValue<bool>("Seguridad:ForzarHttps"))
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// 404 con la marca para páginas (la API sigue devolviendo 404 sin HTML).
app.UseStatusCodePages(async ctx =>
{
    var http = ctx.HttpContext;
    var pagina = Path.Combine(app.Environment.WebRootPath ?? "", "404.html");
    if (http.Response.StatusCode == 404 && !http.Request.Path.StartsWithSegments("/api") && File.Exists(pagina))
    {
        http.Response.ContentType = "text/html; charset=utf-8";
        await http.Response.SendFileAsync(pagina);
    }
});

// =============================================================================
// MIDDLEWARE DE ARCHIVOS ESTÁTICOS (Frontend Vite build en wwwroot)
// =============================================================================
// Headers de seguridad para todo el pipeline
app.Use(async (context, next) =>
{
    // CSP: permite scripts/estilos solo del mismo origen + inline styles (para variables CSS dinámicas)
    // NOTA: 'unsafe-inline' en style-src es necesario porque apply-brand.js setea variables via style.setProperty
    // que genera <style> inline. Alternative: usar CSS custom properties en hoja externa.
    context.Response.Headers[HeaderNames.ContentSecurityPolicy] = 
        "default-src 'self'; " +
        "script-src 'self'; " +
        "style-src 'self' 'unsafe-inline'; " +  // unsafe-inline para variables CSS dinámicas
        "img-src 'self' data:; " +
        "font-src 'self' data:; " +
        "connect-src 'self'; " +
        "frame-ancestors 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'";
    
    // Headers de seguridad adicionales
    context.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
    context.Response.Headers[HeaderNames.XFrameOptions] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    
    await next();
});

// Servir archivos estáticos de wwwroot (generado por Vite build)
// UseStaticFiles antes de UseRouting/UseAuth para que archivos públicos no requieran auth
var staticFileOptions = new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        // Cache busting: Vite genera hashes en nombres de archivo, cache largo para assets hasheados
        var path = ctx.File.Name;
        if (path.Contains('-') && (path.EndsWith(".js") || path.EndsWith(".css") || path.EndsWith(".png") || path.EndsWith(".svg") || path.EndsWith(".ico")))
        {
            // Assets con hash: cache 1 año, inmutable
            ctx.Context.Response.Headers[HeaderNames.CacheControl] = "public, max-age=31536000, immutable";
        }
        else if (path.EndsWith(".html") || path.EndsWith(".webmanifest"))
        {
            // HTML y manifest: no cache (siempre fresco)
            ctx.Context.Response.Headers[HeaderNames.CacheControl] = "no-cache, no-store, must-revalidate";
        }
        else
        {
            // Otros: cache corto
            ctx.Context.Response.Headers[HeaderNames.CacheControl] = "public, max-age=3600";
        }
        
        // Security headers adicionales para archivos estáticos
        ctx.Context.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
    }
};

app.UseStaticFiles(staticFileOptions);

// Fotos de productos (carpeta por producto, editable por el cliente): /media/productos/{id}/principal.webp
var mediaRoot = Ecommerce.Api.Services.Media.ImagenService.RutaMedia(app.Configuration, app.Environment.ContentRootPath);
Directory.CreateDirectory(mediaRoot);
app.UseStaticFiles(new StaticFileOptions { FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(mediaRoot), RequestPath = "/media" });

// Default files (index.html) para rutas /caja/, /dueno/, /tienda/
app.UseDefaultFiles(new DefaultFilesOptions
{
    DefaultFileNames = new[] { "index.html" }
});

// Routing explícito DESPUÉS de los archivos estáticos: si no, el fallback de /tienda/{**path} se elige primero
// y el middleware de estáticos se saltea los .js/.css/.webmanifest de /tienda, /dueno y /caja (la app queda en blanco).
app.UseRouting();

// Mapear rutas SPA a sus index.html (fallback para client-side routing si se añade luego)
app.MapFallbackToFile("/caja/{**path}", "/caja/index.html");
app.MapFallbackToFile("/dueno/{**path}", "/dueno/index.html");
app.MapFallbackToFile("/tienda/{**path}", "/tienda/index.html");

// COMANDOS CLI (deben ejecutarse ANTES de app.Run para poder salir)
// Si args[0] == "crear-admin" o "crear-usuario", ejecuta el comando y sale con el código de retorno.
if (args.Length > 0)
{
    var loggerFactory = app.Services.GetRequiredService<ILoggerFactory>();
    if (args[0] == "crear-admin")
    {
        var logger = loggerFactory.CreateLogger("CrearAdminCommand");
        var exitCode = await CrearAdminCommand.ExecuteAsync(args, app.Services, logger);
        Environment.Exit(exitCode);
    }
    else if (args[0] == "importar-datos")
    {
        var logger = loggerFactory.CreateLogger("ImportarDatosCommand");
        var exitCode = await ImportarDatosCommand.ExecuteAsync(args, app.Services, logger);
        Environment.Exit(exitCode);
    }
    else if (args[0] == "crear-usuario")
    {
        var logger = loggerFactory.CreateLogger("CrearUsuarioCommand");
        var exitCode = await CrearUsuarioCommand.ExecuteAsync(args, app.Services, logger);
        Environment.Exit(exitCode);
    }
}

app.UseAuthModule();
app.MapHealthChecks("/health");
app.MapGet("/api/v1/modulos", () => Results.Ok(new { desactivados = ModulosActivos.Desactivados(app.Configuration) })).AllowAnonymous();
foreach (var module in Assembly.GetExecutingAssembly().GetTypes()
    .Where(type => !type.IsAbstract && !type.IsInterface && typeof(IEndpointModule).IsAssignableFrom(type))
    .Where(type => ModulosActivos.EstaActivo(type, app.Configuration)))
{
    var map = module.GetMethod("Map", BindingFlags.Public | BindingFlags.Static);
    map?.Invoke(null, [app]);
}
app.Run();

public partial class Program;

internal sealed class TenantSessionInterceptor(ITenantContext tenant, ILogger<TenantSessionInterceptor> logger) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        var sucursalId = tenant.SucursalId;
        logger.LogDebug("TenantSessionInterceptor: Setting app.current_sucursal = {SucursalId} (sync)", sucursalId);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.current_sucursal', @sucursal, false)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "sucursal";
        parameter.Value = sucursalId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        command.Parameters.Add(parameter);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        var sucursalId = tenant.SucursalId;
        logger.LogDebug("TenantSessionInterceptor: Setting app.current_sucursal = {SucursalId} (async)", sucursalId);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.current_sucursal', @sucursal, false)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "sucursal";
        parameter.Value = sucursalId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        command.Parameters.Add(parameter);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
