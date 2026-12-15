namespace Doruk.Domain.Denetim;

/// <summary>Denetlenen işlemin sonucu.</summary>
public enum DenetimSonucu
{
    Basarili,
    Basarisiz,

    /// <summary>Yetki yetmediği için reddedildi.</summary>
    Reddedildi,
}

/// <summary>
/// Değiştirilemez denetim kaydı: kim, ne zaman, hangi firma ve işyerinde, ne yaptı, sonuç ne oldu.
/// Şifre, TC kimlik numarası, e-posta veya başka kişisel veri içermez (IP adresi hariç).
/// <para>
/// Tablo yalnızca eklemeye izin verir. Her kayıt, aynı zincirdeki (firma veya sistem) bir önceki kaydın özetini
/// taşır; sıra, önceki özet ve özet veritabanı tetikleyicisince hesaplanır (özetler bu sınıfta yer almaz).
/// </para>
/// </summary>
public sealed class DenetimKaydi
{
    public const int IslemMaxLength = 100;
    public const int HedefMaxLength = 200;
    public const int IpMaxLength = 45;
    public const int KorelasyonMaxLength = 64;

    private DenetimKaydi() { }

    public DenetimKaydi(
        Guid? tenantId,
        Guid? kullaniciId,
        string islem,
        string hedefTur,
        string? hedefId,
        string? ayrintiJson,
        DateTimeOffset zaman,
        DenetimSonucu sonuc = DenetimSonucu.Basarili,
        Guid? isyeriId = null,
        string? ipAdresi = null,
        string? korelasyonId = null)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        KullaniciId = kullaniciId;
        Islem = Kirp(islem, IslemMaxLength)!;
        HedefTur = Kirp(hedefTur, HedefMaxLength)!;
        HedefId = Kirp(hedefId, HedefMaxLength);
        AyrintiJson = ayrintiJson;
        Zaman = zaman;
        Sonuc = sonuc;
        IsyeriId = isyeriId;
        IpAdresi = Kirp(ipAdresi, IpMaxLength);
        KorelasyonId = Kirp(korelasyonId, KorelasyonMaxLength);
    }

    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public Guid? KullaniciId { get; private set; }
    public Guid? IsyeriId { get; private set; }
    public string Islem { get; private set; } = string.Empty;
    public string HedefTur { get; private set; } = string.Empty;
    public string? HedefId { get; private set; }
    public DenetimSonucu Sonuc { get; private set; }

    /// <summary>JSON ayrıntı (ör. değişen alan adları). Değerlerin kendisi asla yazılmaz.</summary>
    public string? AyrintiJson { get; private set; }

    public string? IpAdresi { get; private set; }
    public string? KorelasyonId { get; private set; }
    public DateTimeOffset Zaman { get; private set; }

    /// <summary>Zincirdeki sıra (firma veya sistem zinciri içinde 1'den başlar). Veritabanı atar.</summary>
    public long Sira { get; private set; }

    private static string? Kirp(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}
