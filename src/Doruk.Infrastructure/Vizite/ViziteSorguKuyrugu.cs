using Doruk.Application.Vizite;
using Doruk.Infrastructure.Kimlik;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Doruk.Infrastructure.Vizite;

/// <summary>
/// Bekleyen toplu Vizite sorgularını yürütür (Worker her birkaç saniyede bir <see cref="TurAsync"/> çağırır).
/// Her işyeri kendi kapsamında, sorgunun kiracısı adına işlenir; aynı anda en fazla
/// <c>Vizite:EsZamanliIsyeri</c> (varsayılan 3) işyeri. Yarım kalan sorgu yeniden başlatmada kaldığı yerden sürer.
/// </summary>
public sealed partial class ViziteSorguKuyrugu(IServiceScopeFactory kapsamlar, IConfiguration configuration, ILogger<ViziteSorguKuyrugu> logger)
{
    public async Task TurAsync(CancellationToken ct)
    {
        IReadOnlyList<(Guid TenantId, Guid SorguId)> bekleyenler;
        await using (var k = kapsamlar.CreateAsyncScope())
        {
            using var _ = k.ServiceProvider.GetRequiredService<OzelKapsam>().KurulumBaslat();
            bekleyenler = await k.ServiceProvider.GetRequiredService<ViziteSorguService>().BekleyenlerAsync(ct).ConfigureAwait(false);
        }

        foreach (var (tenantId, sorguId) in bekleyenler)
        {
            await SorguyuYurutAsync(tenantId, sorguId, ct).ConfigureAwait(false);
        }
    }

    private async Task SorguyuYurutAsync(Guid tenantId, Guid sorguId, CancellationToken ct)
    {
        IReadOnlyList<Guid> isyerleri;
        await using (var k = KiraciKapsami(tenantId, out var kapat))
        {
            using (kapat)
            {
                isyerleri = await k.ServiceProvider.GetRequiredService<ViziteSorguService>().CalistirAsync(sorguId, ct).ConfigureAwait(false);
            }
        }

        LogBasladi(logger, sorguId, isyerleri.Count);
        var paralel = Math.Clamp(configuration.GetValue("Vizite:EsZamanliIsyeri", 3), 1, 10);
        await Parallel.ForEachAsync(isyerleri, new ParallelOptions { MaxDegreeOfParallelism = paralel, CancellationToken = ct }, async (isyeriId, t) =>
        {
            await using var k = KiraciKapsami(tenantId, out var kapat);
            using (kapat)
            {
                try
                {
                    await k.ServiceProvider.GetRequiredService<ViziteSorguYurutucu>().IsyeriniIsleAsync(sorguId, isyeriId, t).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (t.IsCancellationRequested)
                {
                    throw;
                }
#pragma warning disable CA1031 // Bir işyerinin hatası diğerlerini durdurmamalı.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    LogIsyeriHatasi(logger, sorguId, isyeriId, ex.GetType().Name);
                    await HataYazAsync(tenantId, sorguId, isyeriId).ConfigureAwait(false);
                }
            }
        }).ConfigureAwait(false);

        // Hata yazılamadığı için (ör. veritabanı kesintisi) tamamlanmayan işyeri varsa sorgu açık kalır, sonraki turda yeniden denenir.
        await using (var k = KiraciKapsami(tenantId, out var kapat))
        {
            using (kapat)
            {
                var s = k.ServiceProvider.GetRequiredService<ViziteSorguService>();
                var dto = await s.GetirAsync(sorguId, false, ct).ConfigureAwait(false);
                if (dto.Biten >= dto.Toplam)
                {
                    await s.BitirAsync(sorguId, ct).ConfigureAwait(false);
                    LogBitti(logger, sorguId, dto.Basarili, dto.Hatali, dto.RaporSayisi);
                }
            }
        }
    }

    private async Task HataYazAsync(Guid tenantId, Guid sorguId, Guid isyeriId)
    {
        try
        {
            await using var k = KiraciKapsami(tenantId, out var kapat);
            using (kapat)
            {
                await k.ServiceProvider.GetRequiredService<ViziteSorguYurutucu>().UygulamaHatasiYazAsync(sorguId, isyeriId, CancellationToken.None).ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // Yazılamazsa işyeri sonraki turda yeniden denenir.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogIsyeriHatasi(logger, sorguId, isyeriId, ex.GetType().Name);
        }
    }

    private AsyncServiceScope KiraciKapsami(Guid tenantId, out IDisposable kapat)
    {
        var k = kapsamlar.CreateAsyncScope();
        kapat = k.ServiceProvider.GetRequiredService<OzelKapsam>().KiraciAdinaBaslat(tenantId);
        return k;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Toplu Vizite sorgusu {SorguId}: {Sayi} işyeri işlenecek")]
    private static partial void LogBasladi(ILogger logger, Guid sorguId, int sayi);

    [LoggerMessage(Level = LogLevel.Information, Message = "Toplu Vizite sorgusu {SorguId} bitti: {Basarili} başarılı, {Hatali} hatalı, {Rapor} rapor")]
    private static partial void LogBitti(ILogger logger, Guid sorguId, int basarili, int hatali, int rapor);

    // İstisna mesajı loglanmaz (kişisel veri içerebilir); yalnızca türü.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Toplu Vizite sorgusu {SorguId}, işyeri {IsyeriId} işlenemedi: {HataTuru}")]
    private static partial void LogIsyeriHatasi(ILogger logger, Guid sorguId, Guid isyeriId, string hataTuru);
}
