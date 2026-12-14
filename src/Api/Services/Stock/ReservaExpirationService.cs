using Ecommerce.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Api.Services.Stock;

/// <summary>
/// BackgroundService que cada minuto libera reservas de stock vencidas (p7c).
/// La lógica multi-instancia vive en <see cref="StockService.LiberarReservasVencidasAsync"/>:
/// reclama las vencidas con UPDATE ... WHERE Estado='Activa' AND VenceUtc &lt; now() RETURNING
/// (una sola instancia gana) y recién ahí aplica el movimiento LiberacionReserva.
/// Doc PostgreSQL (RETURNING + UPDATE atómico):
/// https://www.postgresql.org/docs/16/sql-update.html
/// </summary>
public sealed class ReservaExpirationService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<ReservaExpirationService> _logger;
    private readonly StockOptions _options;

    public ReservaExpirationService(
        IServiceProvider serviceProvider,
        ILogger<ReservaExpirationService> logger,
        IOptions<StockOptions> options)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
        _options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("ReservaExpirationService iniciado (intervalo: 1 minuto, MinutosReserva={Minutos})", _options.MinutosReserva);

        // Usuario de sistema para auditoría (<= 0 → NULL en MovimientosStock.UsuarioId)
        const int usuarioSistemaId = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await LiberarReservasVencidasAsync(usuarioSistemaId, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error en ReservaExpirationService al liberar reservas vencidas");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break; // Salir limpiamente al cancelar
            }
        }

        _logger.LogInformation("ReservaExpirationService detenido");
    }

    private async Task LiberarReservasVencidasAsync(int usuarioSistemaId, CancellationToken ct)
    {
        using var scope = _serviceProvider.CreateScope();
        var stockService = scope.ServiceProvider.GetRequiredService<StockService>();

        var liberadas = await stockService.LiberarReservasVencidasAsync(usuarioSistemaId, ct);

        if (liberadas.Count > 0)
        {
            _logger.LogInformation("ReservaExpirationService: liberadas {Count} reservas vencidas", liberadas.Count);
        }
    }
}
