using Doruk.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Doruk.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Sağlık kontrollerinde kullanılan etiket: trafiğe hazır olmak için gereken bağımlılıklar.</summary>
    public const string ReadyTag = "ready";

    /// <summary>
    /// Altyapı servislerini kaydeder. <c>ConnectionStrings:Doruk</c> tanımlı değilse veritabanı kaydı yapılmaz
    /// (yerel geliştirme ve testlerde veritabanı olmadan çalışabilmek için).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var healthChecks = services.AddHealthChecks();

        var connectionString = configuration.GetConnectionString("Doruk");
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString).Build());
            healthChecks.AddCheck<PostgresHealthCheck>("postgresql", tags: [ReadyTag], timeout: TimeSpan.FromSeconds(5));
        }

        return services;
    }
}
