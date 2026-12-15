using Doruk.Domain.Ortak;
using Doruk.Domain.Sgk;

namespace Doruk.Domain.Vizite;

public enum SorguDurumu
{
    Bekliyor,
    Calisiyor,
    Tamamlandi,
}

/// <summary>
/// Toplu Vizite rapor sorgusu (yalnızca okuma). Worker işyeri işyeri yürütür; ilerleme sayıları işyeri
/// sonuçlarından (<see cref="ViziteSorguSonucu"/>) hesaplanır.
/// </summary>
public sealed class ViziteSorgusu : ITenantOwned
{
    private ViziteSorgusu() { }

    public ViziteSorgusu(Guid tenantId, Guid? baslatan, int toplam, DateTimeOffset zaman)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        BaslatanKullaniciId = baslatan;
        Toplam = toplam;
        OlusturmaZamani = zaman;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? BaslatanKullaniciId { get; private set; }
    public SorguDurumu Durum { get; private set; }
    public int Toplam { get; private set; }
    public DateTimeOffset OlusturmaZamani { get; private set; }
    public DateTimeOffset? BaslamaZamani { get; private set; }
    public DateTimeOffset? BitisZamani { get; private set; }

    public void Baslat(DateTimeOffset zaman)
    {
        Durum = SorguDurumu.Calisiyor;
        BaslamaZamani ??= zaman;
    }

    public void Bitir(DateTimeOffset zaman)
    {
        Durum = SorguDurumu.Tamamlandi;
        BitisZamani = zaman;
    }
}

/// <summary>Toplu sorgudaki bir işyerinin sonucu.</summary>
public sealed class ViziteSorguSonucu : ITenantOwned
{
    public const int AzamiRapor = 100;

    private ViziteSorguSonucu() { }

    public ViziteSorguSonucu(Guid tenantId, Guid sorguId, Guid isyeriId)
    {
        TenantId = tenantId;
        SorguId = sorguId;
        IsyeriId = isyeriId;
    }

    public Guid TenantId { get; private set; }
    public Guid SorguId { get; private set; }
    public Guid IsyeriId { get; private set; }
    public bool Tamamlandi { get; private set; }
    public BaglantiSonucu? Sonuc { get; private set; }
    public string? SgkHataKodu { get; private set; }
    public string? Mesaj { get; private set; }
    public int RaporSayisi { get; private set; }

    /// <summary>SGK en fazla 100 açık rapor döndürür; sınıra ulaşıldıysa daha fazla rapor olabilir.</summary>
    public bool SinirdaKaldi => RaporSayisi >= AzamiRapor;

    public DateTimeOffset? Zaman { get; private set; }

    public void Yaz(BaglantiSonucu sonuc, string? kod, string? mesaj, int raporSayisi, DateTimeOffset zaman)
    {
        Tamamlandi = true;
        Sonuc = sonuc;
        SgkHataKodu = kod is { Length: > 50 } ? kod[..50] : kod;
        Mesaj = mesaj is { Length: > 500 } ? mesaj[..500] : mesaj;
        RaporSayisi = raporSayisi;
        Zaman = zaman;
    }
}
