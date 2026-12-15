using System.Reflection;
using System.Data.Common;
using System.Text.Json.Serialization;
using Ecommerce.Api.Cli;
using Ecommerce.Api.Common;
using Ecommerce.Data;
using Ecommerce.Api.Security;
using Ecommerce.Api.Services.Arca;
using Ecommerce.Api.Services.Barcodes;
using Ecommerce.Api.Services.Pagos;
using Ecommerce.Api.Services.Stock;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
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
    else if (args[0] == "crear-usuario")
    {
        var logger = loggerFactory.CreateLogger("CrearUsuarioCommand");
        var exitCode = await CrearUsuarioCommand.ExecuteAsync(args, app.Services, logger);
        Environment.Exit(exitCode);
    }
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthModule();
app.MapHealthChecks("/health");
foreach (var module in Assembly.GetExecutingAssembly().GetTypes()
    .Where(type => !type.IsAbstract && !type.IsInterface && typeof(IEndpointModule).IsAssignableFrom(type)))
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
