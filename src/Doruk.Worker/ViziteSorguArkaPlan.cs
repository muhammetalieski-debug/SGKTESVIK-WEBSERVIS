using Doruk.Infrastructure.Vizite;

namespace Doruk.Worker;

/// <summary>Bekleyen toplu Vizite sorgularını <c>Vizite:KuyrukAraligiSaniye</c> (varsayılan 5) aralıkla yürütür.</summary>
internal sealed partial class ViziteSorguArkaPlan(ViziteSorguKuyrugu kuyruk, IConfiguration configuration, ILogger<ViziteSorguArkaPlan> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, configuration.GetValue("Vizite:KuyrukAraligiSaniye", 5))));
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await kuyruk.TurAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Kuyruk hatası Worker'ı durdurmamalı; bir sonraki turda yeniden denenir.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogHata(logger, ex.GetType().Name);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Vizite sorgu kuyruğu turu başarısız: {HataTuru}")]
    private static partial void LogHata(ILogger logger, string hataTuru);
}
