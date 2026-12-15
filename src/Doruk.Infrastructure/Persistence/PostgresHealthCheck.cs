using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Doruk.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL erişimini basit bir <c>SELECT 1</c> ile denetler.
/// Hata ayrıntısı (bağlantı dizesi, sunucu mesajı) sağlık yanıtına konmaz; yalnızca loglanır.
/// </summary>
internal sealed class PostgresHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var command = dataSource.CreateCommand("SELECT 1");
            await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException or InvalidOperationException)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "Veritabanına erişilemiyor.", ex);
        }
    }
}
