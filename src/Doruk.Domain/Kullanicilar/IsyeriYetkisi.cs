using Doruk.Domain.Ortak;

namespace Doruk.Domain.Kullanicilar;

/// <summary>Bir işyerindeki yetki türü. SORGU, YAZMA ve ONAY birbirinden bağımsız verilir.</summary>
[Flags]
public enum IsyeriIzni
{
    Yok = 0,

    /// <summary>SGK'dan sorgu yapma ve sonuçları görme.</summary>
    Sorgu = 1,

    /// <summary>SGK'ya gönderilecek işlemi hazırlama (önizleme oluşturma). Gönderim yapamaz.</summary>
    Yazma = 2,

    /// <summary>Hazırlanmış işlemi onaylayıp SGK'ya gönderme.</summary>
    Onay = 4,
}

/// <summary>
/// Kullanıcının belirli bir işyerindeki yetkisi. Kiracı yöneticisi kiracısındaki tüm işyerlerinde tam yetkilidir
/// ve bu kayda ihtiyaç duymaz; diğer roller yalnızca burada listelenen işyerlerini görür.
/// </summary>
public sealed class IsyeriYetkisi : ITenantOwned
{
    private IsyeriYetkisi() { }

    public IsyeriYetkisi(Guid tenantId, Guid kullaniciId, Guid isyeriId, IsyeriIzni izinler)
    {
        TenantId = tenantId;
        KullaniciId = kullaniciId;
        IsyeriId = isyeriId;
        Guncelle(izinler);
    }

    public Guid TenantId { get; private set; }
    public Guid KullaniciId { get; private set; }
    public Guid IsyeriId { get; private set; }
    public bool Sorgu { get; private set; }
    public bool Yazma { get; private set; }
    public bool Onay { get; private set; }

    public IsyeriIzni Izinler =>
        (Sorgu ? IsyeriIzni.Sorgu : 0) | (Yazma ? IsyeriIzni.Yazma : 0) | (Onay ? IsyeriIzni.Onay : 0);

    public void Guncelle(IsyeriIzni izinler)
    {
        if (izinler == IsyeriIzni.Yok)
        {
            throw new DomainException("En az bir izin seçilmelidir; yetkiyi kaldırmak için kaydı silin.");
        }

        // YAZMA veya ONAY, işyerini görmeyi (SORGU) gerektirir.
        Sorgu = true;
        Yazma = izinler.HasFlag(IsyeriIzni.Yazma);
        Onay = izinler.HasFlag(IsyeriIzni.Onay);
    }
}
