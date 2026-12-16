using Doruk.Application.Denetim;
using Doruk.Application.Ortak;
using Doruk.Domain.Ortak;
using Doruk.Domain.Tesvik;
using Doruk.RuleEngine.Tesvik;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Tesvik;

public sealed record TesvikTanimiDto(
    string Kod,
    string Ad,
    string YasalDayanak,
    string? KaynakUrl,
    string Yontem,
    DateOnly UygulamaBaslangic,
    DateOnly? UygulamaBitis,
    DateOnly? IseGirisBaslangic,
    DateOnly? IseGirisBitis,
    bool IlaveIstihdamGerekli,
    bool IsyeriBazinda,
    string Dogrulama,
    bool Yururlukte,
    bool Hesaplaniyor,
    IReadOnlyList<string> BirlikteUygulanabilir,
    string? Notlar);

public sealed record MevzuatParametresiDto(
    Guid Id,
    string Anahtar,
    DateOnly Baslangic,
    DateOnly? Bitis,
    decimal Deger,
    string Dogrulama,
    string? KaynakUrl,
    string? Aciklama,
    DateTimeOffset Zaman);

public sealed record ParametreEkle(string Anahtar, DateOnly Baslangic, DateOnly? Bitis, decimal Deger, string Dogrulama, string? KaynakUrl, string? Aciklama);

/// <summary>Bellekte hazırlanmış mevzuat: hesap motoru için parametre tablosu ve katalog.</summary>
public sealed record MevzuatPaketi(ParametreTablosu Parametreler, IReadOnlyList<TesvikTanimi> Katalog);

/// <summary>
/// Tarih bazlı mevzuat parametre tablosu ve teşvik kataloğu. Oranlar kodda değil bu tablolardadır.
/// İlk kurulumda ve sürüm yükseltmelerinde <see cref="TohumlaAsync"/> yalnızca eksik satırları ekler; kullanıcının
/// eklediği değerlere dokunmaz.
/// </summary>
public sealed class MevzuatService(IDorukDbContext db, ITenantContext tenant, DenetimKaydedici denetim, TimeProvider saat)
{
    public async Task<int> TohumlaAsync(CancellationToken ct)
    {
        var zaman = saat.GetUtcNow();
        var mevcut = (await db.MevzuatParametreleri.Select(p => new { p.Anahtar, p.Baslangic }).ToListAsync(ct).ConfigureAwait(false))
            .Select(p => (p.Anahtar, p.Baslangic)).ToHashSet();
        var eklenen = 0;
        foreach (var p in MevzuatTohumu.Parametreler.Where(p => !mevcut.Contains((p.Anahtar, p.Baslangic))))
        {
            db.MevzuatParametreleri.Add(new MevzuatParametresi(p.Anahtar, p.Baslangic, p.Bitis, p.Deger, p.Dogrulama.ToString(), p.KaynakUrl, "İlk kurulum (destekal.sgk.gov.tr, 16.12.2026)", null, zaman));
            eklenen++;
        }

        var kodlar = await db.TesvikTanimlari.Select(t => t.Kod).ToListAsync(ct).ConfigureAwait(false);
        var sira = 0;
        foreach (var t in MevzuatTohumu.Katalog)
        {
            sira++;
            if (kodlar.Contains(t.Kod))
            {
                continue;
            }

            db.TesvikTanimlari.Add(new TesvikTanimiKaydi(t.Kod, t.Ad, t.YasalDayanak, t.KaynakUrl, t.Yontem.ToString(), t.UygulamaBaslangic, t.UygulamaBitis,
                t.IseGirisBaslangic, t.IseGirisBitis, t.IlaveIstihdamGerekli, t.IsyeriBazinda, t.Dogrulama.ToString(), string.Join(',', t.BirlikteUygulanabilir), t.Notlar, sira));
            eklenen++;
        }

        if (eklenen > 0)
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return eklenen;
    }

    public async Task<MevzuatPaketi> PaketAsync(CancellationToken ct)
    {
        var parametreler = await db.MevzuatParametreleri.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
        var tanimlar = await db.TesvikTanimlari.AsNoTracking().OrderBy(t => t.Sira).ToListAsync(ct).ConfigureAwait(false);
        return new MevzuatPaketi(
            new ParametreTablosu(parametreler.Select(p => new ParametreDegeri(p.Anahtar, p.Baslangic, p.Bitis, p.Deger, Enum.Parse<DogrulamaDurumu>(p.Dogrulama), p.KaynakUrl))),
            [.. tanimlar.Select(Donustur)]);
    }

    public async Task<IReadOnlyList<TesvikTanimiDto>> KatalogAsync(CancellationToken ct)
    {
        var bugun = Donem.Tarihten(DateOnly.FromDateTime(saat.GetLocalNow().DateTime));
        var tanimlar = await db.TesvikTanimlari.AsNoTracking().OrderBy(t => t.Sira).ToListAsync(ct).ConfigureAwait(false);
        return [.. tanimlar.Select(k =>
        {
            var t = Donustur(k);
            return new TesvikTanimiDto(t.Kod, t.Ad, t.YasalDayanak, t.KaynakUrl, k.Yontem, t.UygulamaBaslangic, t.UygulamaBitis,
                t.IseGirisBaslangic, t.IseGirisBitis, t.IlaveIstihdamGerekli, t.IsyeriBazinda, k.Dogrulama, t.Yururlukte(bugun),
                t.Yontem != HesapYontemi.Hesaplanmaz && t.Dogrulama != DogrulamaDurumu.Kaldirildi, t.BirlikteUygulanabilir, t.Notlar);
        })];
    }

    public async Task<IReadOnlyList<MevzuatParametresiDto>> ParametrelerAsync(CancellationToken ct) =>
        await db.MevzuatParametreleri.AsNoTracking()
            .OrderBy(p => p.Anahtar).ThenByDescending(p => p.Baslangic)
            .Select(p => new MevzuatParametresiDto(p.Id, p.Anahtar, p.Baslangic, p.Bitis, p.Deger, p.Dogrulama, p.KaynakUrl, p.Aciklama, p.Zaman))
            .ToListAsync(ct).ConfigureAwait(false);

    /// <summary>
    /// Yeni dönem değeri ekler (yalnızca süper yönetici). Aynı anahtarın açık kalan önceki satırı yeni başlangıçtan bir gün
    /// önce kapatılır; eski değerler silinmez, geçmiş dönem hesapları değişmez.
    /// </summary>
    public async Task<MevzuatParametresiDto> EkleAsync(ParametreEkle e, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (!tenant.SuperYonetici)
        {
            throw new ForbiddenException("Mevzuat parametrelerini yalnızca süper yönetici değiştirebilir.");
        }

        var anahtar = (e.Anahtar ?? string.Empty).Trim().ToUpperInvariant();
        if (await db.MevzuatParametreleri.AnyAsync(p => p.Anahtar == anahtar && p.Baslangic == e.Baslangic, ct).ConfigureAwait(false))
        {
            throw new ConflictException("Bu anahtar için aynı başlangıç tarihli bir değer zaten var.");
        }

        foreach (var onceki in await db.MevzuatParametreleri
            .Where(p => p.Anahtar == anahtar && p.Baslangic < e.Baslangic && (p.Bitis == null || p.Bitis >= e.Baslangic))
            .ToListAsync(ct).ConfigureAwait(false))
        {
            onceki.Kapat(e.Baslangic);
        }

        var yeni = new MevzuatParametresi(anahtar, e.Baslangic, e.Bitis, e.Deger, e.Dogrulama, e.KaynakUrl, e.Aciklama, tenant.KullaniciId, saat.GetUtcNow());
        db.MevzuatParametreleri.Add(yeni);
        denetim.Ekle(new DenetimOlayi("mevzuat.parametre_ekle", "mevzuat_parametresi", yeni.Id.ToString())
        {
            Ayrinti = new { yeni.Anahtar, yeni.Baslangic, yeni.Bitis, yeni.Deger, yeni.Dogrulama },
        });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return new MevzuatParametresiDto(yeni.Id, yeni.Anahtar, yeni.Baslangic, yeni.Bitis, yeni.Deger, yeni.Dogrulama, yeni.KaynakUrl, yeni.Aciklama, yeni.Zaman);
    }

    private static TesvikTanimi Donustur(TesvikTanimiKaydi k) => new(
        k.Kod, k.Ad, k.YasalDayanak, k.KaynakUrl,
        Enum.TryParse<HesapYontemi>(k.Yontem, out var y) ? y : HesapYontemi.Hesaplanmaz,
        k.UygulamaBaslangic, k.UygulamaBitis, k.IseGirisBaslangic, k.IseGirisBitis, k.IlaveIstihdamGerekli, k.IsyeriBazinda,
        Enum.Parse<DogrulamaDurumu>(k.Dogrulama),
        k.BirlikteUygulanabilir.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        k.Notlar);
}
