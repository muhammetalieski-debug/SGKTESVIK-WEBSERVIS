using Doruk.Domain.Isyerleri;
using Doruk.Domain.Sgk;

namespace Doruk.Application.Sgk;

/// <summary>
/// Bağlantı için kasadan çözülmüş bilgiler. Yalnızca bellekte, bağlantı süresince yaşar; <see cref="ToString"/>
/// değerleri yazmaz. İstemci, yalnızca <see cref="ISgkBaglantiIstemcisi.GerekliAlanlar"/> listesindeki alanları alır.
/// </summary>
public sealed class SgkGirisBilgisi(Guid isyeriId, string sicilNo, IReadOnlyDictionary<SgkKimlikAlani, string> alanlar)
{
    public Guid IsyeriId { get; } = isyeriId;

    /// <summary>İşyerinin 26 haneli sicil numarası (gizli bilgi değildir).</summary>
    public string SicilNo { get; } = sicilNo;

    public string Al(SgkKimlikAlani alan) =>
        alanlar.TryGetValue(alan, out var d) ? d : throw new InvalidOperationException($"{alan} alanı istemciye verilmedi.");

    public override string ToString() => $"{nameof(SgkGirisBilgisi)} {{ İşyeri = {IsyeriId}, değerler gizli }}";
}

/// <summary>SGK'ya giriş denemesinin sonucu. <see cref="Istek"/> ve <see cref="Yanit"/> loglanmadan önce maskelenir.</summary>
public sealed record SgkGirisSonucu(BaglantiSonucu Sonuc, string? SgkHataKodu = null, string? SgkMesaji = null, int? HttpDurum = null)
{
    public string? Istek { get; init; }

    public string? Yanit { get; init; }

    public override string ToString() => $"{nameof(SgkGirisSonucu)} {{ Sonuc = {Sonuc}, SgkHataKodu = {SgkHataKodu}, HttpDurum = {HttpDurum} }}";
}

/// <summary>
/// Bir SGK servisine yalnızca giriş deneyen istemci (Integration.Sgk). Girişten sonra oturum hemen kapatılır;
/// SGK'ya veri gönderen hiçbir işlem çağrılmaz.
/// </summary>
public interface ISgkBaglantiIstemcisi
{
    SgkServisi Servis { get; }

    /// <summary>Yapılandırmada açık mı? Kapalıysa bağlantı testi SGK'yı çağırmaz.</summary>
    bool Etkin { get; }

    IReadOnlyList<SgkKimlikAlani> GerekliAlanlar { get; }

    /// <summary>
    /// Girişi dener. Ağ hatası ve zaman aşımı istisna olarak değil <see cref="BaglantiSonucu.ErisimHatasi"/>
    /// olarak döner. Hatalı şifrede yeniden deneme yapılmaz.
    /// </summary>
    Task<SgkGirisSonucu> GirisDeneAsync(SgkGirisBilgisi bilgi, CancellationToken ct);
}

/// <summary>Bir işyerine ilişkin bildirimi alacak kullanıcılar: işyerinde ONAY yetkisi olanlar ve kiracı yöneticileri.</summary>
public interface IBildirimAlicilari
{
    Task<IReadOnlyList<Guid>> IsyeriSorumlulariAsync(Guid tenantId, Guid isyeriId, CancellationToken ct);
}

/// <summary>Firmalar arası SGK hata kodu sözlüğü.</summary>
public interface ISgkHataKodlari
{
    /// <summary>Kodu döner; sözlükte yoksa açıklaması boş (tanımsız) olarak ekler. Eşzamanlı eklemeye dayanıklıdır.</summary>
    Task<SgkHataKodu> BulVeyaEkleAsync(SgkServisi servis, string kod, CancellationToken ct);
}
