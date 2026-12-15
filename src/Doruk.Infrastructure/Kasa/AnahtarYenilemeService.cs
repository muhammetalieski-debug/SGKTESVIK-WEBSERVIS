using System.Text.Json;
using Doruk.Application.Isyerleri;
using Doruk.Application.Ortak;
using Doruk.Domain.Denetim;
using Doruk.Domain.Isyerleri;
using Doruk.Infrastructure.Kimlik;
using Doruk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Doruk.Infrastructure.Kasa;

/// <summary>Anahtar yenilemenin sonucu.</summary>
public sealed record AnahtarYenilemeSonucu(int FirmaSayisi, int YenidenSifrelenenDeger, int YenidenSarilanAnahtar);

/// <summary>
/// Anahtar yenileme (yalnızca süper yönetici): her firma ve sistem için yeni veri anahtarı sürümü oluşturur,
/// SGK kimlik bilgilerini ve kullanıcı belirteçlerini yeni sürümle yeniden şifreler, tüm veri anahtarlarını
/// kasanın güncel ana anahtarıyla yeniden sarar. Eski sürümler silinmez (oturum anahtarları onlarla okunur).
/// </summary>
public sealed class AnahtarYenilemeService(IServiceScopeFactory kapsamlar, ITenantContext tenant, IDorukDbContext db, TimeProvider saat)
{
    public async Task<AnahtarYenilemeSonucu> YenileAsync(CancellationToken ct)
    {
        if (!tenant.SuperYonetici)
        {
            throw new ForbiddenException("Anahtar yenileme yalnızca süper yönetici tarafından yapılabilir.");
        }

        var firmalar = await db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct).ConfigureAwait(false);
        int deger = 0, sarilan = 0;

        foreach (var firma in firmalar)
        {
            await using var kapsam = kapsamlar.CreateAsyncScope();
            using var _ = kapsam.ServiceProvider.GetRequiredService<OzelKapsam>().KiraciAdinaBaslat(firma);
            var (d, s) = await KapsamdaYenileAsync(kapsam.ServiceProvider, firma, ct).ConfigureAwait(false);
            deger += d;
            sarilan += s;
        }

        await using (var kapsam = kapsamlar.CreateAsyncScope())
        {
            var (d, s) = await KapsamdaYenileAsync(kapsam.ServiceProvider, null, ct).ConfigureAwait(false);
            deger += d;
            sarilan += s;
        }

        var sonuc = new AnahtarYenilemeSonucu(firmalar.Count, deger, sarilan);
        db.DenetimKayitlari.Add(new DenetimKaydi(null, tenant.KullaniciId, "kasa.anahtar_yenile", "sistem", null,
            JsonSerializer.Serialize(sonuc), saat.GetUtcNow()));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return sonuc;
    }

    private static async Task<(int Deger, int Sarilan)> KapsamdaYenileAsync(IServiceProvider sp, Guid? firma, CancellationToken ct)
    {
        var depo = sp.GetRequiredService<VeriAnahtariDeposu>();
        var koruyucu = sp.GetRequiredService<GizliVeriKoruyucu>();
        var db = sp.GetRequiredService<DorukDbContext>();
        await depo.YeniSurumAsync(firma, ct).ConfigureAwait(false);
        var sayi = 0;

        if (firma is { } f)
        {
            foreach (var k in await db.IsyeriSgkKimlikleri.ToListAsync(ct).ConfigureAwait(false))
            {
                foreach (var alan in Enum.GetValues<SgkKimlikAlani>())
                {
                    if (k.Oku(alan) is { } eski)
                    {
                        var baglam = SgkKimlikService.Baglam(k.IsyeriId, alan);
                        var duz = await koruyucu.CozAsync(f, baglam, eski, ct).ConfigureAwait(false);
                        k.Yaz(alan, await koruyucu.SifreleAsync(f, baglam, duz, ct).ConfigureAwait(false), k.KullaniciAdiSonHaneler);
                        sayi++;
                    }
                }
            }
        }

        var belirtecler = await (
                from t in db.UserTokens
                join u in db.Users on t.UserId equals u.Id
                where u.TenantId == firma && t.Value != null
                select t)
            .ToListAsync(ct).ConfigureAwait(false);
        foreach (var t in belirtecler.Where(t => GizliVeriKoruyucu.Sifreli(t.Value)))
        {
            var baglam = DorukUserStore.Baglam(t.UserId, t.LoginProvider, t.Name);
            var duz = await koruyucu.MetinCozAsync(firma, baglam, t.Value!, ct).ConfigureAwait(false);
            t.Value = await koruyucu.MetinSifreleAsync(firma, baglam, duz, ct).ConfigureAwait(false);
            sayi++;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return (sayi, await depo.YenidenSarAsync(firma, ct).ConfigureAwait(false));
    }
}
