using Doruk.Application.Denetim;
using Doruk.Application.Kasa;
using Doruk.Application.Kullanicilar;
using Doruk.Application.Ortak;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Kullanicilar;
using Doruk.Domain.Ortak;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Isyerleri;

/// <summary>İşyerinin SGK kimlik bilgilerinin durumu. Şifreler ve kullanıcı adı asla dönmez.</summary>
public sealed record SgkKimlikDurumu(
    Guid IsyeriId,
    bool KullaniciAdiTanimli,
    string? KullaniciAdiMaskeli,
    bool EkKullaniciKoduTanimli,
    bool SistemSifresiTanimli,
    bool IsyeriSifresiTanimli,
    bool ViziteSifresiTanimli,
    Guid? GuncelleyenKullaniciId,
    DateTimeOffset? GuncellemeZamani,
    DateTimeOffset? SonTestZamani,
    string? SonTestSonucu);

/// <summary>
/// SGK kimlik bilgisi yazma isteği. Boş (null) bırakılan alan değişmez; alanı silmek için DELETE kullanılır.
/// <see cref="ToString"/> değerleri yazmaz (yanlışlıkla loglanırsa sızmasın).
/// </summary>
public sealed record SgkKimlikGuncelle(
    string? KullaniciAdi,
    string? EkKullaniciKodu,
    string? SistemSifresi,
    string? IsyeriSifresi,
    string? ViziteSifresi)
{
    public override string ToString() => $"{nameof(SgkKimlikGuncelle)} {{ değerler gizli }}";
}

/// <summary>
/// SGK kimlik bilgisi kasası. Okuma (durum) SORGU, yazma ve silme ONAY yetkisi ister (kiracı yöneticisi tüm
/// işyerlerinde yetkilidir). Şifre çözme yalnızca uygulama içinde, SGK bağlantısı sırasında yapılır (P6).
/// </summary>
public sealed class SgkKimlikService(IDorukDbContext db, ITenantContext tenant, IsyeriYetkiService yetki, IGizliVeriKoruyucu koruyucu, DenetimKaydedici denetim, TimeProvider saat)
{
    public const int SifreMaxLength = 128;
    public const int EkKullaniciKoduMaxLength = 50;

    public async Task<SgkKimlikDurumu> DurumAsync(Guid isyeriId, CancellationToken ct)
    {
        await yetki.GerekliAsync(isyeriId, IsyeriIzni.Sorgu, ct).ConfigureAwait(false);
        var k = await db.IsyeriSgkKimlikleri.AsNoTracking().FirstOrDefaultAsync(x => x.IsyeriId == isyeriId, ct).ConfigureAwait(false);
        return Durum(isyeriId, k);
    }

    public async Task<SgkKimlikDurumu> YazAsync(Guid isyeriId, SgkKimlikGuncelle istek, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(istek);
        var degerler = Dogrula(istek);
        await yetki.GerekliAsync(isyeriId, IsyeriIzni.Onay, ct).ConfigureAwait(false);
        var tenantId = tenant.GerekliTenantId;

        var k = await db.IsyeriSgkKimlikleri.FirstOrDefaultAsync(x => x.IsyeriId == isyeriId, ct).ConfigureAwait(false);
        if (k is null)
        {
            k = new IsyeriSgkKimligi(tenantId, isyeriId);
            db.IsyeriSgkKimlikleri.Add(k);
        }

        foreach (var (alan, deger) in degerler)
        {
            var sifreli = await koruyucu.SifreleAsync(tenantId, Baglam(isyeriId, alan), deger, ct).ConfigureAwait(false);
            k.Yaz(alan, sifreli, alan == SgkKimlikAlani.KullaniciAdi ? deger[^2..] : null);
        }

        k.Damgala(tenant.KullaniciId, saat.GetUtcNow());
        Denetle(tenantId, "sgk_kimlik.yaz", isyeriId, degerler.Select(d => d.Alan));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Durum(isyeriId, k);
    }

    public async Task<SgkKimlikDurumu> SilAsync(Guid isyeriId, SgkKimlikAlani alan, CancellationToken ct)
    {
        await yetki.GerekliAsync(isyeriId, IsyeriIzni.Onay, ct).ConfigureAwait(false);
        var tenantId = tenant.GerekliTenantId;
        var k = await db.IsyeriSgkKimlikleri.FirstOrDefaultAsync(x => x.IsyeriId == isyeriId, ct).ConfigureAwait(false);
        if (k is null || !k.Tanimli(alan))
        {
            return Durum(isyeriId, k);
        }

        k.Yaz(alan, null);
        k.Damgala(tenant.KullaniciId, saat.GetUtcNow());
        Denetle(tenantId, "sgk_kimlik.sil", isyeriId, [alan]);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Durum(isyeriId, k);
    }

    /// <summary>Şifreli alanın bağlamı: firma + işyeri + alan. Kayıt başka işyerine veya alana kopyalanırsa çözülemez.</summary>
    public static string Baglam(Guid isyeriId, SgkKimlikAlani alan) => $"isyeri/{isyeriId:N}/sgk/{alan}";

    private void Denetle(Guid tenantId, string islem, Guid isyeriId, IEnumerable<SgkKimlikAlani> alanlar) =>
        denetim.Ekle(new DenetimOlayi(islem, "isyeri", isyeriId.ToString())
        {
            KiraciId = tenantId,
            IsyeriId = isyeriId,
            Ayrinti = new { alanlar = alanlar.Select(a => a.ToString()).ToArray() },
        });

    /// <summary>Girilen alanları doğrular; hata mesajları girilen değeri içermez.</summary>
    public static List<(SgkKimlikAlani Alan, string Deger)> Dogrula(SgkKimlikGuncelle i)
    {
        ArgumentNullException.ThrowIfNull(i);
        var sonuc = new List<(SgkKimlikAlani, string)>();
        if (i.KullaniciAdi is { } ka)
        {
            // SGK kullanıcı adı TC kimlik numarasıdır (şartname). TC doğrulama algoritması uygulanmaz.
            if (ka.Length != 11 || !ka.All(char.IsAsciiDigit) || ka[0] == '0')
            {
                throw new DomainException("Kullanıcı adı 11 haneli TC kimlik numarası olmalıdır.");
            }

            sonuc.Add((SgkKimlikAlani.KullaniciAdi, ka));
        }

        if (i.EkKullaniciKodu is { } ek)
        {
            if (string.IsNullOrWhiteSpace(ek) || ek.Length > EkKullaniciKoduMaxLength)
            {
                throw new DomainException($"Ek kullanıcı kodu boş olamaz ve en fazla {EkKullaniciKoduMaxLength} karakter olabilir.");
            }

            sonuc.Add((SgkKimlikAlani.EkKullaniciKodu, ek));
        }

        Sifre(sonuc, SgkKimlikAlani.SistemSifresi, i.SistemSifresi, "Sistem şifresi");
        Sifre(sonuc, SgkKimlikAlani.IsyeriSifresi, i.IsyeriSifresi, "İşyeri şifresi");
        Sifre(sonuc, SgkKimlikAlani.ViziteSifresi, i.ViziteSifresi, "Vizite şifresi");

        if (sonuc.Count == 0)
        {
            throw new DomainException("En az bir alan girilmelidir.");
        }

        return sonuc;
    }

    private static void Sifre(List<(SgkKimlikAlani, string)> sonuc, SgkKimlikAlani alan, string? deger, string ad)
    {
        if (deger is null)
        {
            return;
        }

        // SGK şifre kuralları DOĞRULANMADI: yalnızca boş olmama ve uzunluk sınırı denetlenir.
        if (string.IsNullOrWhiteSpace(deger) || deger.Length > SifreMaxLength)
        {
            throw new DomainException($"{ad} boş olamaz ve en fazla {SifreMaxLength} karakter olabilir.");
        }

        sonuc.Add((alan, deger));
    }

    private static SgkKimlikDurumu Durum(Guid isyeriId, IsyeriSgkKimligi? k) => new(
        isyeriId,
        k?.KullaniciAdi is not null,
        k?.KullaniciAdi is not null ? "*********" + k.KullaniciAdiSonHaneler : null,
        k?.EkKullaniciKodu is not null,
        k?.SistemSifresi is not null,
        k?.IsyeriSifresi is not null,
        k?.ViziteSifresi is not null,
        k?.GuncelleyenKullaniciId,
        k?.GuncellemeZamani,
        k?.SonTestZamani,
        k?.SonTestSonucu);
}
