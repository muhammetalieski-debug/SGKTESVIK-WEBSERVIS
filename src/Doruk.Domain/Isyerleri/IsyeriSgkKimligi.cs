using Doruk.Domain.Ortak;

namespace Doruk.Domain.Isyerleri;

/// <summary>İşyerinin SGK kimlik bilgisi alanları. Hepsi şifreli saklanır.</summary>
public enum SgkKimlikAlani
{
    /// <summary>SGK İşveren Sistemi kullanıcı adı (TC kimlik numarası).</summary>
    KullaniciAdi,

    /// <summary>Ek kullanıcı kodu. Biçimi DOĞRULANMADI.</summary>
    EkKullaniciKodu,

    SistemSifresi,

    IsyeriSifresi,

    /// <summary>Vizite / web servis şifresi; işyeri şifresinden ayrı olup olmadığı DOĞRULANMADI.</summary>
    ViziteSifresi,
}

/// <summary>
/// Bir işyerinin SGK'ya bağlanırken kullanılan kimlik bilgileri. Değerler yalnızca şifreli hâlde tutulur
/// (AES-256-GCM, firma veri anahtarıyla); bu sınıf düz metin görmez.
/// </summary>
public sealed class IsyeriSgkKimligi : ITenantOwned
{
    private IsyeriSgkKimligi() { }

    public IsyeriSgkKimligi(Guid tenantId, Guid isyeriId)
    {
        TenantId = tenantId;
        IsyeriId = isyeriId;
    }

    public Guid TenantId { get; private set; }
    public Guid IsyeriId { get; private set; }
    public byte[]? KullaniciAdi { get; private set; }

    /// <summary>Kullanıcı adının son iki hanesi; maskeli gösterim için.</summary>
    public string? KullaniciAdiSonHaneler { get; private set; }

    public byte[]? EkKullaniciKodu { get; private set; }
    public byte[]? SistemSifresi { get; private set; }
    public byte[]? IsyeriSifresi { get; private set; }
    public byte[]? ViziteSifresi { get; private set; }
    public Guid? GuncelleyenKullaniciId { get; private set; }
    public DateTimeOffset GuncellemeZamani { get; private set; }

    /// <summary>Son bağlantı testinin zamanı ve sonucu (P6).</summary>
    public DateTimeOffset? SonTestZamani { get; private set; }

    public string? SonTestSonucu { get; private set; }

    public uint Surum { get; private set; }

    public bool Tanimli(SgkKimlikAlani alan) => Oku(alan) is not null;

    public byte[]? Oku(SgkKimlikAlani alan) => alan switch
    {
        SgkKimlikAlani.KullaniciAdi => KullaniciAdi,
        SgkKimlikAlani.EkKullaniciKodu => EkKullaniciKodu,
        SgkKimlikAlani.SistemSifresi => SistemSifresi,
        SgkKimlikAlani.IsyeriSifresi => IsyeriSifresi,
        SgkKimlikAlani.ViziteSifresi => ViziteSifresi,
        _ => throw new ArgumentOutOfRangeException(nameof(alan)),
    };

    /// <summary>Şifreli değeri yazar. <paramref name="sonHaneler"/> yalnızca kullanıcı adı için verilir.</summary>
    public void Yaz(SgkKimlikAlani alan, byte[]? sifreli, string? sonHaneler = null)
    {
        switch (alan)
        {
            case SgkKimlikAlani.KullaniciAdi:
                KullaniciAdi = sifreli;
                KullaniciAdiSonHaneler = sifreli is null ? null : sonHaneler;
                break;
            case SgkKimlikAlani.EkKullaniciKodu:
                EkKullaniciKodu = sifreli;
                break;
            case SgkKimlikAlani.SistemSifresi:
                SistemSifresi = sifreli;
                break;
            case SgkKimlikAlani.IsyeriSifresi:
                IsyeriSifresi = sifreli;
                break;
            case SgkKimlikAlani.ViziteSifresi:
                ViziteSifresi = sifreli;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(alan));
        }
    }

    public void Damgala(Guid? kullaniciId, DateTimeOffset zaman)
    {
        GuncelleyenKullaniciId = kullaniciId;
        GuncellemeZamani = zaman;
    }
}
