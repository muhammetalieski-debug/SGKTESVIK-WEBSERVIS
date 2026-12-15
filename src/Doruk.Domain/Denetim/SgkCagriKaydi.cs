using Doruk.Domain.Ortak;

namespace Doruk.Domain.Denetim;

/// <summary>
/// SGK servis çağrısının teknik kaydı (sorun giderme için). İstek ve yanıt yalnızca maskelenmiş ve kısaltılmış
/// hâliyle saklanır; şifre, kullanıcı adı ve TC kimlik numarası yazılmaz. Kayıtlar saklama süresi (varsayılan
/// 90 gün) dolunca Worker tarafından silinir. Denetim kaydından farklı olarak değiştirilemezlik garantisi yoktur.
/// </summary>
public sealed class SgkCagriKaydi : ITenantOwned
{
    public const int ServisMaxLength = 50;
    public const int IslemMaxLength = 100;
    public const int HataKoduMaxLength = 50;
    public const int GovdeMaxLength = 16_000;

    private SgkCagriKaydi() { }

    public SgkCagriKaydi(
        Guid tenantId,
        Guid? isyeriId,
        string servis,
        string islem,
        DateTimeOffset baslangic,
        int sureMs,
        int? httpDurum,
        string? sgkHataKodu,
        bool basarili,
        string? istek,
        string? yanit,
        string? korelasyonId)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        IsyeriId = isyeriId;
        Servis = Kirp(servis, ServisMaxLength)!;
        Islem = Kirp(islem, IslemMaxLength)!;
        Baslangic = baslangic;
        SureMs = sureMs;
        HttpDurum = httpDurum;
        SgkHataKodu = Kirp(sgkHataKodu, HataKoduMaxLength);
        Basarili = basarili;
        Istek = Kirp(istek, GovdeMaxLength);
        Yanit = Kirp(yanit, GovdeMaxLength);
        KorelasyonId = Kirp(korelasyonId, DenetimKaydi.KorelasyonMaxLength);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? IsyeriId { get; private set; }
    public string Servis { get; private set; } = string.Empty;
    public string Islem { get; private set; } = string.Empty;
    public DateTimeOffset Baslangic { get; private set; }
    public int SureMs { get; private set; }
    public int? HttpDurum { get; private set; }
    public string? SgkHataKodu { get; private set; }
    public bool Basarili { get; private set; }

    /// <summary>Maskelenmiş istek gövdesi.</summary>
    public string? Istek { get; private set; }

    /// <summary>Maskelenmiş yanıt gövdesi.</summary>
    public string? Yanit { get; private set; }

    public string? KorelasyonId { get; private set; }

    private static string? Kirp(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}
