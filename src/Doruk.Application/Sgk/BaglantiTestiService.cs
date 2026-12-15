using System.Diagnostics;
using Doruk.Application.Denetim;
using Doruk.Application.Isyerleri;
using Doruk.Application.Kasa;
using Doruk.Application.Kullanicilar;
using Doruk.Application.Ortak;
using Doruk.Domain.Bildirimler;
using Doruk.Domain.Denetim;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Kullanicilar;
using Doruk.Domain.Ortak;
using Doruk.Domain.Sgk;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Sgk;

public sealed record BaglantiTestiIstegi(SgkServisi Servis);

/// <summary>Bağlantı testinin sonucu. Şifre, kullanıcı adı veya SGK yanıt gövdesi içermez.</summary>
public sealed record BaglantiTestiSonucu(
    Guid IsyeriId,
    SgkServisi Servis,
    BaglantiSonucu Sonuc,
    string Mesaj,
    string? SgkHataKodu,
    string? SgkHataAciklamasi,
    DateTimeOffset Zaman,
    bool TestDurduruldu);

/// <summary>Bir işyerinin bir servise son bağlantı durumu.</summary>
public sealed record BaglantiDurumuDto(
    SgkServisi Servis,
    bool Etkin,
    DateTimeOffset? SonDenemeZamani,
    BaglantiSonucu? SonSonuc,
    string? SonSgkHataKodu,
    int ArdisikHataliKimlik,
    bool TestDurduruldu);

/// <summary>
/// SGK bağlantı testi: kasadaki bilgilerle yalnızca giriş denenir, oturum kapatılır. SGK'ya veri gönderilmez, bu
/// yüzden SORGU yetkisi yeterlidir. Şifreler yalnızca bellekte çözülür, hiçbir kayda veya yanıta girmez.
/// <list type="bullet">
/// <item>Deneme sınırı: aynı işyeri ve servis için dakikada bir test (HTTP 429).</item>
/// <item>Arka arkaya <see cref="SgkBaglantiDurumu.KilitEsigi"/> hatalı şifreden sonra test, kasadaki bilgiler
/// değişene kadar durur (SGK hesabının kilitlenmemesi için; HTTP 409).</item>
/// <item>Sonuç kasa kaydına, SGK çağrı loguna ve denetim kaydına yazılır; hatalı şifre ve erişim hatası işyeri
/// sorumlularına uygulama içi bildirim olarak gider.</item>
/// </list>
/// </summary>
public sealed class BaglantiTestiService(
    IDorukDbContext db,
    ITenantContext tenant,
    IsyeriYetkiService yetki,
    IGizliVeriKoruyucu koruyucu,
    IEnumerable<ISgkBaglantiIstemcisi> istemciler,
    ISgkCagriGunlugu gunluk,
    ISgkHataKodlari hataKodlari,
    IBildirimAlicilari alicilar,
    DenetimKaydedici denetim,
    TimeProvider saat)
{
    public static readonly TimeSpan DenemeAraligi = TimeSpan.FromMinutes(1);

    public const string DenetimIslemi = "sgk.baglanti_testi";
    public const string BildirimTuru = "sgk.baglanti";

    public async Task<IReadOnlyList<BaglantiDurumuDto>> DurumlarAsync(Guid isyeriId, CancellationToken ct)
    {
        await yetki.GerekliAsync(isyeriId, IsyeriIzni.Sorgu, ct).ConfigureAwait(false);
        var durumlar = await db.SgkBaglantiDurumlari.AsNoTracking().Where(d => d.IsyeriId == isyeriId).ToListAsync(ct).ConfigureAwait(false);
        var kimlikZamani = await db.IsyeriSgkKimlikleri.AsNoTracking().Where(k => k.IsyeriId == isyeriId)
            .Select(k => (DateTimeOffset?)k.GuncellemeZamani).FirstOrDefaultAsync(ct).ConfigureAwait(false);

        return Enum.GetValues<SgkServisi>().Select(s =>
        {
            var d = durumlar.FirstOrDefault(x => x.Servis == s);
            return new BaglantiDurumuDto(
                s,
                Istemci(s) is { Etkin: true },
                d?.SonDenemeZamani,
                d?.SonSonuc,
                d?.SonSgkHataKodu,
                d?.ArdisikHataliKimlik ?? 0,
                d is not null && kimlikZamani is { } kz && d.Kilitli(kz));
        }).ToList();
    }

    public async Task<BaglantiTestiSonucu> TestEtAsync(Guid isyeriId, BaglantiTestiIstegi istek, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(istek);
        if (!Enum.IsDefined(istek.Servis))
        {
            throw new DomainException("Geçersiz servis.");
        }

        await yetki.GerekliAsync(isyeriId, IsyeriIzni.Sorgu, ct).ConfigureAwait(false);
        var tenantId = tenant.GerekliTenantId;
        var servis = istek.Servis;
        var simdi = saat.GetUtcNow();

        var istemci = Istemci(servis);
        if (istemci is not { Etkin: true })
        {
            return await CagrisizSonucAsync(isyeriId, servis, BaglantiSonucu.EtkinDegil,
                "Bu servis için SGK bağlantısı henüz etkin değil; SGK'ya istek gönderilmedi.", null, ct).ConfigureAwait(false);
        }

        var kimlik = await db.IsyeriSgkKimlikleri.AsNoTracking().FirstOrDefaultAsync(k => k.IsyeriId == isyeriId, ct).ConfigureAwait(false);
        var eksik = istemci.GerekliAlanlar.Where(a => kimlik?.Tanimli(a) != true).ToList();
        if (kimlik is null || eksik.Count > 0)
        {
            return await CagrisizSonucAsync(isyeriId, servis, BaglantiSonucu.EksikKimlik,
                $"Bu servis için gereken bilgiler kasada tanımlı değil: {string.Join(", ", eksik.Select(AlanAdi))}. SGK'ya istek gönderilmedi.",
                eksik, ct).ConfigureAwait(false);
        }

        // Denemeyi önce kaydet: eşzamanlı ikinci deneme sürüm çakışmasıyla (409) reddedilir, SGK iki kez çağrılmaz.
        var durum = await db.SgkBaglantiDurumlari.FirstOrDefaultAsync(d => d.IsyeriId == isyeriId && d.Servis == servis, ct).ConfigureAwait(false);
        if (durum is null)
        {
            durum = new SgkBaglantiDurumu(tenantId, isyeriId, servis);
            db.SgkBaglantiDurumlari.Add(durum);
        }

        if (durum.Kilitli(kimlik.GuncellemeZamani))
        {
            throw new ConflictException(
                "Arka arkaya iki hatalı şifre: SGK hesabının kilitlenmemesi için bağlantı testi durduruldu. Kasadaki bilgileri güncelledikten sonra tekrar deneyin.");
        }

        if (durum.SonDenemeZamani is { } son && simdi - son < DenemeAraligi)
        {
            throw new CokSikIstekException("Bu işyeri ve servis için dakikada en fazla bir bağlantı testi yapılabilir. Biraz sonra tekrar deneyin.");
        }

        durum.DenemeBaslat(simdi, kimlik.GuncellemeZamani);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        var sicil = await db.Workplaces.AsNoTracking().Where(w => w.Id == isyeriId).Select(w => w.SicilNo).FirstAsync(ct).ConfigureAwait(false);
        var alanlar = new Dictionary<SgkKimlikAlani, string>();
        foreach (var alan in istemci.GerekliAlanlar)
        {
            alanlar[alan] = await koruyucu.CozAsync(tenantId, SgkKimlikService.Baglam(isyeriId, alan), kimlik.Oku(alan)!, ct).ConfigureAwait(false);
        }

        var sure = Stopwatch.StartNew();
        SgkGirisSonucu giris;
        try
        {
            giris = await istemci.GirisDeneAsync(new SgkGirisBilgisi(isyeriId, sicil, alanlar), ct).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            giris = new SgkGirisSonucu(BaglantiSonucu.ErisimHatasi);
        }
        catch (TimeoutException)
        {
            giris = new SgkGirisSonucu(BaglantiSonucu.ErisimHatasi);
        }
        finally
        {
            alanlar.Clear();
        }

        sure.Stop();

        // SGK çağrıldıktan sonra kayıtlar istek iptal edilse de yazılır.
        var bitis = saat.GetUtcNow();
        durum.SonucYaz(giris.Sonuc, giris.SgkHataKodu, bitis);
        var durduruldu = durum.Kilitli(kimlik.GuncellemeZamani);

        string? aciklama = null;
        if (giris.SgkHataKodu is { Length: > 0 } kod)
        {
            aciklama = (await hataKodlari.BulVeyaEkleAsync(servis, kod, CancellationToken.None).ConfigureAwait(false)).Mesaj;
        }

        var mesaj = Mesaj(giris.Sonuc, aciklama, giris.SgkHataKodu, durduruldu);
        var ozet = $"{servis}: {giris.Sonuc}";
        await db.IsyeriSgkKimlikleri.Where(k => k.IsyeriId == isyeriId)
            .ExecuteUpdateAsync(u => u.SetProperty(k => k.SonTestZamani, bitis).SetProperty(k => k.SonTestSonucu, ozet), CancellationToken.None)
            .ConfigureAwait(false);

        denetim.Ekle(new DenetimOlayi(DenetimIslemi, "isyeri", isyeriId.ToString())
        {
            KiraciId = tenantId,
            IsyeriId = isyeriId,
            Sonuc = giris.Sonuc == BaglantiSonucu.Basarili ? DenetimSonucu.Basarili : DenetimSonucu.Basarisiz,
            Ayrinti = new { servis = servis.ToString(), sonuc = giris.Sonuc.ToString(), sgkHataKodu = giris.SgkHataKodu, testDurduruldu = durduruldu },
        });

        if (giris.Sonuc is BaglantiSonucu.HataliKimlik or BaglantiSonucu.ErisimHatasi)
        {
            await BildirAsync(tenantId, isyeriId, servis, mesaj, bitis).ConfigureAwait(false);
        }

        // Çağrı logu kaydı, yukarıdaki değişikliklerle aynı işlemde yazılır.
        await gunluk.YazAsync(new SgkCagrisi(
            isyeriId, servis.ToString(), "giris", simdi, sure.Elapsed, giris.HttpDurum, giris.SgkHataKodu,
            giris.Sonuc == BaglantiSonucu.Basarili, giris.Istek, giris.Yanit), CancellationToken.None).ConfigureAwait(false);
        await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);

        return new BaglantiTestiSonucu(isyeriId, servis, giris.Sonuc, mesaj, giris.SgkHataKodu, aciklama, bitis, durduruldu);
    }

    private ISgkBaglantiIstemcisi? Istemci(SgkServisi servis) => istemciler.FirstOrDefault(i => i.Servis == servis);

    private async Task<BaglantiTestiSonucu> CagrisizSonucAsync(
        Guid isyeriId, SgkServisi servis, BaglantiSonucu sonuc, string mesaj, IReadOnlyList<SgkKimlikAlani>? eksik, CancellationToken ct)
    {
        var zaman = saat.GetUtcNow();
        await denetim.KaydetAsync(new DenetimOlayi(DenetimIslemi, "isyeri", isyeriId.ToString())
        {
            IsyeriId = isyeriId,
            Sonuc = DenetimSonucu.Basarisiz,
            Ayrinti = new { servis = servis.ToString(), sonuc = sonuc.ToString(), eksikAlanlar = eksik?.Select(a => a.ToString()).ToArray() },
        }, ct).ConfigureAwait(false);
        return new BaglantiTestiSonucu(isyeriId, servis, sonuc, mesaj, null, null, zaman, false);
    }

    private async Task BildirAsync(Guid tenantId, Guid isyeriId, SgkServisi servis, string mesaj, DateTimeOffset zaman)
    {
        var unvan = await db.Workplaces.AsNoTracking().Where(w => w.Id == isyeriId).Select(w => w.Unvan).FirstAsync().ConfigureAwait(false);
        var baslik = $"SGK bağlantı testi başarısız: {unvan} ({ServisAdi(servis)})";
        foreach (var kullanici in await alicilar.IsyeriSorumlulariAsync(tenantId, isyeriId, CancellationToken.None).ConfigureAwait(false))
        {
            db.Bildirimler.Add(new Bildirim(tenantId, kullanici, BildirimTuru, baslik, mesaj, isyeriId, zaman));
        }
    }

    private static string Mesaj(BaglantiSonucu sonuc, string? aciklama, string? kod, bool durduruldu) => sonuc switch
    {
        BaglantiSonucu.Basarili => "SGK bağlantısı başarılı.",
        BaglantiSonucu.HataliKimlik when durduruldu =>
            "SGK kullanıcı adını veya şifreyi kabul etmedi. Arka arkaya iki hatalı deneme oldu: SGK hesabının kilitlenmemesi için test, kasadaki bilgiler güncellenene kadar durduruldu.",
        BaglantiSonucu.HataliKimlik =>
            "SGK kullanıcı adını veya şifreyi kabul etmedi. Bir hatalı deneme daha olursa test, bilgiler güncellenene kadar durdurulur.",
        BaglantiSonucu.SgkHatasi => aciklama is null
            ? $"SGK bir hata döndürdü (kod {kod ?? "yok"}). Bu kodun açıklaması henüz tanımlı değil."
            : $"SGK bir hata döndürdü (kod {kod}): {aciklama}",
        BaglantiSonucu.ErisimHatasi => "SGK'ya ulaşılamadı (ağ hatası, zaman aşımı veya SGK'nın geçici hatası). Bir süre sonra tekrar deneyin.",
        _ => sonuc.ToString(),
    };

    private static string ServisAdi(SgkServisi s) => s switch
    {
        SgkServisi.Vizite => "Vizite",
        SgkServisi.IsverenSistemi => "İşveren Sistemi",
        _ => s.ToString(),
    };

    private static string AlanAdi(SgkKimlikAlani a) => a switch
    {
        SgkKimlikAlani.KullaniciAdi => "kullanıcı adı",
        SgkKimlikAlani.EkKullaniciKodu => "ek kullanıcı kodu",
        SgkKimlikAlani.SistemSifresi => "sistem şifresi",
        SgkKimlikAlani.IsyeriSifresi => "işyeri şifresi",
        SgkKimlikAlani.ViziteSifresi => "vizite şifresi",
        _ => a.ToString(),
    };
}
