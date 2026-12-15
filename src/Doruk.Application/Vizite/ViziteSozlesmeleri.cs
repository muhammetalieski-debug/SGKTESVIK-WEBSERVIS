using Doruk.Application.Sgk;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Vizite;

namespace Doruk.Application.Vizite;

/// <summary>Vizite okuma sonucu: giriş sonucu ve (giriş başarılıysa) açık raporlar.</summary>
public sealed record ViziteOkumaSonucu(SgkGirisSonucu Giris, IReadOnlyList<ViziteRaporBilgisi> Raporlar)
{
    /// <summary>Rapor sorgusunun SGK sonuç kodu (giriş başarılı, sorgu hatalıysa).</summary>
    public string? SorguHataKodu { get; init; }

    public string? SorguMesaji { get; init; }

    /// <summary>Rapor çağrısının HTTP durumu ve süresi (çağrı logu için; gövde kişisel veri içerdiğinden loglanmaz).</summary>
    public int? SorguHttpDurum { get; init; }

    public TimeSpan SorguSuresi { get; init; }

    public bool SorguBasarili => Giris.Sonuc == Domain.Sgk.BaglantiSonucu.Basarili && SorguHataKodu is null;
}

/// <summary>
/// Vizite'den yalnızca rapor OKUYAN istemci. SGK'ya veri gönderen (onay, okundu kapatma, personelim değildir,
/// iletişim bilgisi) hiçbir metot bu sözleşmeye eklenemez (mimari test).
/// </summary>
public interface ISgkViziteOkuyucu
{
    bool Etkin { get; }

    IReadOnlyList<SgkKimlikAlani> GerekliAlanlar { get; }

    /// <summary>Giriş yapar ve poliklinik tarihi <paramref name="tarih"/>'ten küçük ilk 100 açık raporu okur.</summary>
    Task<ViziteOkumaSonucu> AcikRaporlariOkuAsync(SgkGirisBilgisi bilgi, DateOnly tarih, CancellationToken ct);
}
