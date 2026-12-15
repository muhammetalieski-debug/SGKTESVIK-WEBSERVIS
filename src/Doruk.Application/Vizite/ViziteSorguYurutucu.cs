using Doruk.Application.Denetim;
using Doruk.Application.Isyerleri;
using Doruk.Application.Kasa;
using Doruk.Application.Ortak;
using Doruk.Application.Sgk;
using Doruk.Domain.Denetim;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Sgk;
using Doruk.Domain.Vizite;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Vizite;

/// <summary>
/// Toplu sorgudaki tek bir işyerini işler (Worker, kiracı adına kapsamda çağırır). Yalnızca okuma yapılır.
/// Hatalı şifre koruması bağlantı testiyle ortaktır: arka arkaya 2 hatalı şifreden sonra işyeri, bilgiler
/// güncellenene kadar sorgulanmaz.
/// </summary>
public sealed class ViziteSorguYurutucu(
    IDorukDbContext db,
    ITenantContext tenant,
    IGizliVeriKoruyucu koruyucu,
    ISgkViziteOkuyucu okuyucu,
    ISgkCagriGunlugu gunluk,
    ISgkHataKodlari hataKodlari,
    DenetimKaydedici denetim,
    TimeProvider saat)
{
    public const string DenetimIslemi = "vizite.rapor_sorgu";

    public static string Baglam(Guid isyeriId, string medulaRaporId, string alan) => $"vizite/{isyeriId:N}/{medulaRaporId}/{alan}";

    public async Task IsyeriniIsleAsync(Guid sorguId, Guid isyeriId, CancellationToken ct)
    {
        var tenantId = tenant.GerekliTenantId;
        var sonuc = await db.ViziteSorguSonuclari.FirstAsync(s => s.SorguId == sorguId && s.IsyeriId == isyeriId, ct).ConfigureAwait(false);
        if (sonuc.Tamamlandi)
        {
            return;
        }

        var sorgu = await db.ViziteSorgulari.AsNoTracking().FirstAsync(s => s.Id == sorguId, ct).ConfigureAwait(false);
        var simdi = saat.GetUtcNow();

        if (!okuyucu.Etkin)
        {
            await BitirAsync(sorgu, sonuc, BaglantiSonucu.EtkinDegil, null, "Vizite bağlantısı etkin değil; SGK'ya istek gönderilmedi.", 0, ct).ConfigureAwait(false);
            return;
        }

        var kimlik = await db.IsyeriSgkKimlikleri.AsNoTracking().FirstOrDefaultAsync(k => k.IsyeriId == isyeriId, ct).ConfigureAwait(false);
        if (kimlik is null || okuyucu.GerekliAlanlar.Any(a => !kimlik.Tanimli(a)))
        {
            await BitirAsync(sorgu, sonuc, BaglantiSonucu.EksikKimlik, null, "Kullanıcı kodu, ek kod veya işyeri şifresi eksik.", 0, ct).ConfigureAwait(false);
            return;
        }

        var durum = await db.SgkBaglantiDurumlari.FirstOrDefaultAsync(d => d.IsyeriId == isyeriId && d.Servis == SgkServisi.Vizite, ct).ConfigureAwait(false);
        if (durum is null)
        {
            durum = new SgkBaglantiDurumu(tenantId, isyeriId, SgkServisi.Vizite);
            db.SgkBaglantiDurumlari.Add(durum);
        }

        if (durum.Kilitli(kimlik.GuncellemeZamani))
        {
            await BitirAsync(sorgu, sonuc, BaglantiSonucu.HataliKimlik, null,
                "Arka arkaya iki hatalı şifre nedeniyle bu işyeri durduruldu; bilgileri güncelleyin.", 0, ct).ConfigureAwait(false);
            return;
        }

        durum.DenemeBaslat(simdi, kimlik.GuncellemeZamani);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        var sicil = await db.Workplaces.AsNoTracking().Where(w => w.Id == isyeriId).Select(w => w.SicilNo).FirstAsync(ct).ConfigureAwait(false);
        var alanlar = new Dictionary<SgkKimlikAlani, string>();
        foreach (var alan in okuyucu.GerekliAlanlar)
        {
            alanlar[alan] = await koruyucu.CozAsync(tenantId, SgkKimlikService.Baglam(isyeriId, alan), kimlik.Oku(alan)!, ct).ConfigureAwait(false);
        }

        ViziteOkumaSonucu okuma;
        var sure = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            // Yarının tarihi: bugün dahil tüm açık raporlar.
            var tarih = DateOnly.FromDateTime(simdi.UtcDateTime).AddDays(1);
            okuma = await okuyucu.AcikRaporlariOkuAsync(new SgkGirisBilgisi(isyeriId, sicil, alanlar), tarih, ct).ConfigureAwait(false);
        }
        finally
        {
            alanlar.Clear();
        }

        sure.Stop();
        var bitis = saat.GetUtcNow();
        var g = okuma.Giris;
        durum.SonucYaz(g.Sonuc, g.SgkHataKodu, bitis);
        await gunluk.YazAsync(new SgkCagrisi(isyeriId, nameof(SgkServisi.Vizite), "wsLogin", simdi, sure.Elapsed - okuma.SorguSuresi, g.HttpDurum,
            g.SgkHataKodu, g.Sonuc == BaglantiSonucu.Basarili, g.Istek, g.Yanit), CancellationToken.None).ConfigureAwait(false);

        if (g.Sonuc != BaglantiSonucu.Basarili)
        {
            string? aciklama = g.SgkMesaji;
            if (g.SgkHataKodu is { Length: > 0 } kod)
            {
                aciklama = (await hataKodlari.BulVeyaEkleAsync(SgkServisi.Vizite, kod, CancellationToken.None).ConfigureAwait(false)).Mesaj ?? aciklama;
            }

            await BitirAsync(sorgu, sonuc, g.Sonuc, g.SgkHataKodu, aciklama ?? Mesaj(g.Sonuc), 0, CancellationToken.None).ConfigureAwait(false);
            return;
        }

        // Rapor yanıtı kişisel (sağlık) veri içerdiğinden gövdesi loglanmaz; yalnızca sayı ve durum yazılır.
        await gunluk.YazAsync(new SgkCagrisi(isyeriId, nameof(SgkServisi.Vizite), "raporAramaTarihile", simdi, okuma.SorguSuresi, okuma.SorguHttpDurum,
            okuma.SorguHataKodu, okuma.SorguBasarili, null, $"{okuma.Raporlar.Count} rapor"), CancellationToken.None).ConfigureAwait(false);
        if (!okuma.SorguBasarili)
        {
            await BitirAsync(sorgu, sonuc, okuma.SorguHataKodu is "HTTP" ? BaglantiSonucu.ErisimHatasi : BaglantiSonucu.SgkHatasi,
                okuma.SorguHataKodu, okuma.SorguMesaji ?? "Rapor sorgusu başarısız.", 0, CancellationToken.None).ConfigureAwait(false);
            return;
        }

        await RaporlariYazAsync(tenantId, isyeriId, okuma.Raporlar, bitis).ConfigureAwait(false);
        await BitirAsync(sorgu, sonuc, BaglantiSonucu.Basarili, null,
            okuma.Raporlar.Count >= ViziteSorguSonucu.AzamiRapor ? "SGK en fazla 100 açık rapor döndürür; daha fazla rapor olabilir." : null,
            okuma.Raporlar.Count, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// İşlenirken beklenmeyen hata alan işyerini hatalı olarak kapatır; sorgu sonsuza dek yeniden denenmez.
    /// Hata ayrıntısı kişisel veri içerebileceğinden kayda yazılmaz (uygulama logunda yalnızca türü vardır).
    /// </summary>
    public async Task UygulamaHatasiYazAsync(Guid sorguId, Guid isyeriId, CancellationToken ct)
    {
        var sonuc = await db.ViziteSorguSonuclari.FirstAsync(s => s.SorguId == sorguId && s.IsyeriId == isyeriId, ct).ConfigureAwait(false);
        if (sonuc.Tamamlandi)
        {
            return;
        }

        var sorgu = await db.ViziteSorgulari.AsNoTracking().FirstAsync(s => s.Id == sorguId, ct).ConfigureAwait(false);
        await BitirAsync(sorgu, sonuc, BaglantiSonucu.ErisimHatasi, null,
            "Beklenmeyen uygulama hatası; işyeri işlenemedi. Sorguyu yeniden başlatabilirsiniz.", 0, ct).ConfigureAwait(false);
    }

    private async Task RaporlariYazAsync(Guid tenantId, Guid isyeriId, IReadOnlyList<ViziteRaporBilgisi> raporlar, DateTimeOffset zaman)
    {
        var idler = raporlar.Select(r => r.MedulaRaporId).ToList();
        var mevcut = await db.ViziteRaporlari.Where(r => r.IsyeriId == isyeriId && idler.Contains(r.MedulaRaporId))
            .ToDictionaryAsync(r => r.MedulaRaporId).ConfigureAwait(false);
        foreach (var b in raporlar)
        {
            if (!mevcut.TryGetValue(b.MedulaRaporId, out var r))
            {
                r = new ViziteRaporu(tenantId, isyeriId, b.MedulaRaporId, zaman);
                db.ViziteRaporlari.Add(r);
            }

            var tc = b.TcKimlikNo is { Length: > 0 } t ? await koruyucu.SifreleAsync(tenantId, Baglam(isyeriId, b.MedulaRaporId, "tc"), t, CancellationToken.None).ConfigureAwait(false) : null;
            var ad = b.AdSoyad is { Length: > 0 } a ? await koruyucu.SifreleAsync(tenantId, Baglam(isyeriId, b.MedulaRaporId, "ad"), a, CancellationToken.None).ConfigureAwait(false) : null;
            r.Guncelle(b, tc, b.TcKimlikNo is { Length: >= 2 } t2 ? t2[^2..] : null, ad, zaman);
        }

        // Vizite yalnızca açık raporları döndürür: listede artık olmayan rapor kapanmıştır (onaylanmış veya süresi geçmiş).
        // Kişisel sağlık verisi gereğinden uzun tutulmaz; yerel kopyası silinir. SGK 100 kayıt sınırına ulaşıldıysa liste
        // eksik olabileceğinden hiçbir şey silinmez.
        if (raporlar.Count < ViziteSorguSonucu.AzamiRapor)
        {
            await db.ViziteRaporlari.Where(r => r.IsyeriId == isyeriId && !idler.Contains(r.MedulaRaporId))
                .ExecuteDeleteAsync().ConfigureAwait(false);
        }
    }

    private async Task BitirAsync(ViziteSorgusu sorgu, ViziteSorguSonucu sonuc, BaglantiSonucu s, string? kod, string? mesaj, int raporSayisi, CancellationToken ct)
    {
        sonuc.Yaz(s, kod, mesaj, raporSayisi, saat.GetUtcNow());
        denetim.Ekle(new DenetimOlayi(DenetimIslemi, "isyeri", sonuc.IsyeriId.ToString())
        {
            KiraciId = sorgu.TenantId,
            KullaniciId = sorgu.BaslatanKullaniciId,
            IsyeriId = sonuc.IsyeriId,
            Sonuc = s == BaglantiSonucu.Basarili ? DenetimSonucu.Basarili : DenetimSonucu.Basarisiz,
            Ayrinti = new { sorguId = sorgu.Id, sonuc = s.ToString(), sgkHataKodu = kod, raporSayisi },
        });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    private static string Mesaj(BaglantiSonucu s) => s switch
    {
        BaglantiSonucu.HataliKimlik => "SGK kullanıcı kodunu, ek kodu veya şifreyi kabul etmedi.",
        BaglantiSonucu.ErisimHatasi => "SGK'ya ulaşılamadı.",
        _ => "SGK bir hata döndürdü.",
    };
}
