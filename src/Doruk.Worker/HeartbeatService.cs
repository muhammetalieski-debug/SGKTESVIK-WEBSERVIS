using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Doruk.Worker;

/// <summary>
/// Faz 1 iskeleti: Worker'ın ayakta olduğunu ve bağımlılıklarına eriştiğini periyodik olarak loglar.
/// Zamanlanmış işler (Hangfire) vizite kontrolüyle birlikte Faz 2'de eklenecek.
/// </summary>
internal sealed partial class HeartbeatService(
    HealthCheckService healthChecks,
    IConfiguration configuration,
    ILogger<HeartbeatService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(configuration.GetValue("Worker:KalpAtisiSaniye", 300));
        using var timer = new PeriodicTimer(interval);

        do
        {
            var report = await healthChecks.CheckHealthAsync(stoppingToken).ConfigureAwait(false);
            LogHeartbeat(logger, report.Status);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Worker kalp atışı: {SaglikDurumu}")]
    private static partial void LogHeartbeat(ILogger logger, HealthStatus saglikDurumu);
}
