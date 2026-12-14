using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.Tests.Integracion;

/// <summary>
/// Crea IServiceProvider internos de EF Core para tests con UseInternalServiceProvider.
///
/// Por qué: ServiceProviderCache.Instance es estático y global al proceso; cada DbContextOptions
/// DISTINTO sin UseInternalServiceProvider crea un service provider interno nuevo y a partir del
/// 20º EF lanza ManyServiceProvidersCreatedWarning como error (falso positivo en tests, donde hay
/// decenas de hosts WebApplicationFactory; en producción hay un solo host y no pasa).
/// Con UseInternalServiceProvider esos contextos NO entran al contador global.
///
/// Importante: EF/Npgsql exigen que todos los contextos que comparten un provider interno usen
/// el MISMO data source, así que cada factory de tests crea el suyo propio (ligado a su
/// NpgsqlDataSource) y los sitios puntuales crean uno por uso.
/// Doc: https://learn.microsoft.com/ef/core/logging-events/many-service-providers-created
/// </summary>
internal static class EfTestInternalProviders
{
    public static IServiceProvider Npgsql() =>
        new ServiceCollection().AddEntityFrameworkNpgsql().BuildServiceProvider();

    public static IServiceProvider InMemory() =>
        new ServiceCollection().AddEntityFrameworkInMemoryDatabase().BuildServiceProvider();

    public static IServiceProvider Sqlite() =>
        new ServiceCollection().AddEntityFrameworkSqlite().BuildServiceProvider();
}
