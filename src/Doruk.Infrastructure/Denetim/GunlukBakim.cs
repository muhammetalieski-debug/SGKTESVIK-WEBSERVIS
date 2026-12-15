using Doruk.Application.Denetim;
using Doruk.Infrastructure.Kimlik;
using Doruk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Doruk.Infrastructure.Denetim;

/// <summary>Günlük bakımın sonucu.</summary>
public sealed record BakimSonucu(bool Calisti, ZincirDogrulamaSonucu? Zincir, int SilinenSgkCagrisi);

/// <summary>
/// Günlük sistem bakımı (Worker):
/// <list type="number">
/// <item>Tüm denetim zincirlerini doğrular, her zincirin son özetini teknik loga yazar (dış kopya: kayıtlar
/// sonradan baştan hesaplansa bile log arşivindeki özetle karşılaştırılabilir). Bozuk zincir hata olarak loglanır.</item>
/// <item>Saklama süresi (<c>Loglama:SgkCagriSaklamaGun</c>, varsayılan 90) dolan SGK çağrı loglarını siler.
/// Denetim kayıtları silinmez.</item>
/// </list>
/// Birden fazla Worker örneği varsa veritabanı kilidiyle yalnızca biri çalışır.
/// </summary>
public sealed partial class GunlukBakim(IServiceScopeFactory kapsamlar, IConfiguration configuration, TimeProvider saat, ILogger<GunlukBakim> logger)
{
    private const long KilitAnahtari = 0x444F52554B42414B; // "DORUKBAK"

    public async Task<BakimSonucu> CalistirAsync(CancellationToken ct)
    {
        await using var kapsam = kapsamlar.CreateAsyncScope();
        var sp = kapsam.ServiceProvider;
        using var _ = sp.GetRequiredService<OzelKapsam>().KurulumBaslat();
        var db = sp.GetRequiredService<DorukDbContext>();

        var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        await using (tx.ConfigureAwait(false))
        {
            var kilit = await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({KilitAnahtari}) AS \"Value\"").SingleAsync(ct).ConfigureAwait(false);
            if (!kilit)
            {
                LogAtlandi(logger);
                return new BakimSonucu(false, null, 0);
            }

            var zincir = await sp.GetRequiredService<DenetimService>().DogrulaAsync(ct).ConfigureAwait(false);
            foreach (var z in zincir.Zincirler)
            {
                if (z.Saglam)
                {
                    LogZincir(logger, z.KiraciId, z.KayitSayisi, z.SonOzet);
                }
                else
                {
                    LogBozuk(logger, z.KiraciId, z.IlkBozukSira, z.Sorun);
                }
            }

            var gun = Math.Max(1, configuration.GetValue("Loglama:SgkCagriSaklamaGun", 90));
            var sinir = saat.GetUtcNow().AddDays(-gun);
            var silinen = await db.SgkCagriKayitlari.Where(x => x.Baslangic < sinir).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            LogSilindi(logger, silinen, gun);

            await tx.CommitAsync(ct).ConfigureAwait(false);
            return new BakimSonucu(true, zincir, silinen);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Günlük bakım başka bir Worker örneğinde çalışıyor; atlandı")]
    private static partial void LogAtlandi(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Denetim zinciri sağlam: firma {KiraciId} (boşsa sistem), {KayitSayisi} kayıt, son özet {SonOzet}")]
    private static partial void LogZincir(ILogger logger, Guid? kiraciId, long kayitSayisi, string? sonOzet);

    [LoggerMessage(Level = LogLevel.Error, Message = "DENETİM ZİNCİRİ BOZUK: firma {KiraciId} (boşsa sistem), ilk bozuk sıra {IlkBozukSira} ({Sorun})")]
    private static partial void LogBozuk(ILogger logger, Guid? kiraciId, long? ilkBozukSira, string? sorun);

    [LoggerMessage(Level = LogLevel.Information, Message = "Saklama süresi ({SaklamaGun} gün) dolan {Silinen} SGK çağrı logu silindi")]
    private static partial void LogSilindi(ILogger logger, int silinen, int saklamaGun);
}
