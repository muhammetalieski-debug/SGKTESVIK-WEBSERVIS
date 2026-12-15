using Doruk.Infrastructure.Denetim;

namespace Doruk.Worker;

/// <summary>Günlük bakımı (<see cref="GunlukBakim"/>) açılışta ve ardından <c>Worker:BakimAraligiSaat</c> aralıkla çalıştırır.</summary>
internal sealed partial class BakimService(GunlukBakim bakim, IConfiguration configuration, ILogger<BakimService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var aralik = TimeSpan.FromHours(Math.Max(1, configuration.GetValue("Worker:BakimAraligiSaat", 24)));
        using var timer = new PeriodicTimer(aralik);
        do
        {
            try
            {
                await bakim.CalistirAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Bakım hatası Worker'ı durdurmamalı; bir sonraki turda yeniden denenir.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogHata(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Günlük bakım başarısız")]
    private static partial void LogHata(ILogger logger, Exception ex);
}
