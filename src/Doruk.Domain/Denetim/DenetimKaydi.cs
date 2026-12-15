namespace Doruk.Domain.Denetim;

/// <summary>
/// Değiştirilemez denetim kaydı: kim, ne zaman, hangi kayıtta ne yaptı. Şifre, TC kimlik numarası veya başka
/// kişisel veri içermez. Tablo yalnızca eklemeye izin verir (UPDATE / DELETE veritabanı düzeyinde engellenir).
/// </summary>
public sealed class DenetimKaydi
{
    public const int IslemMaxLength = 100;
    public const int HedefMaxLength = 100;

    private DenetimKaydi() { }

    public DenetimKaydi(Guid? tenantId, Guid? kullaniciId, string islem, string hedefTur, string? hedefId, string? ayrintiJson, DateTimeOffset zaman)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        KullaniciId = kullaniciId;
        Islem = islem;
        HedefTur = hedefTur;
        HedefId = hedefId;
        AyrintiJson = ayrintiJson;
        Zaman = zaman;
    }

    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public Guid? KullaniciId { get; private set; }
    public string Islem { get; private set; } = string.Empty;
    public string HedefTur { get; private set; } = string.Empty;
    public string? HedefId { get; private set; }

    /// <summary>JSON ayrıntı (ör. değişen alan adları). Değerlerin kendisi asla yazılmaz.</summary>
    public string? AyrintiJson { get; private set; }

    public DateTimeOffset Zaman { get; private set; }
}
