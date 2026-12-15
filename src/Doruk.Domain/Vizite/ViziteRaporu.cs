using Doruk.Domain.Ortak;

namespace Doruk.Domain.Vizite;

/// <summary>
/// SGK Vizite'den okunan istirahat raporu (sağlık verisi, KVKK özel nitelikli). TC kimlik numarası ve ad soyad
/// yalnızca şifreli saklanır; listede TC'nin son iki hanesi gösterilir. Kayıt yalnızca okuma sonucudur; SGK'da
/// rapor onaylanmaz veya kapatılmaz.
/// </summary>
public sealed class ViziteRaporu : ITenantOwned
{
    public const int KisaMetinMaxLength = 50;
    public const int UzunMetinMaxLength = 200;

    private ViziteRaporu() { }

    public ViziteRaporu(Guid tenantId, Guid isyeriId, string medulaRaporId, DateTimeOffset zaman)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        IsyeriId = isyeriId;
        MedulaRaporId = Kirp(medulaRaporId, KisaMetinMaxLength)!;
        IlkGorulme = zaman;
        SonGorulme = zaman;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid IsyeriId { get; private set; }
    public string MedulaRaporId { get; private set; } = string.Empty;
    public string? RaporTakipNo { get; private set; }
    public string? RaporSiraNo { get; private set; }

    /// <summary>Şifreli TC kimlik numarası.</summary>
    public byte[]? TcKimlikNo { get; private set; }

    public string? TcSonHaneler { get; private set; }

    /// <summary>Şifreli ad soyad.</summary>
    public byte[]? AdSoyad { get; private set; }

    public int? Vaka { get; private set; }
    public string? VakaAdi { get; private set; }
    public string? RaporDurumu { get; private set; }
    public DateOnly? PoliklinikTarihi { get; private set; }
    public DateOnly? AyaktaBaslama { get; private set; }
    public DateOnly? AyaktaBitis { get; private set; }
    public DateOnly? YatarakBaslama { get; private set; }
    public DateOnly? YatarakBitis { get; private set; }
    public DateOnly? IsbasiKontrol { get; private set; }
    public DateTimeOffset IlkGorulme { get; private set; }
    public DateTimeOffset SonGorulme { get; private set; }

    public void Guncelle(ViziteRaporBilgisi b, byte[]? tcSifreli, string? tcSonHaneler, byte[]? adSoyadSifreli, DateTimeOffset zaman)
    {
        ArgumentNullException.ThrowIfNull(b);
        RaporTakipNo = Kirp(b.RaporTakipNo, KisaMetinMaxLength);
        RaporSiraNo = Kirp(b.RaporSiraNo, KisaMetinMaxLength);
        TcKimlikNo = tcSifreli;
        TcSonHaneler = tcSonHaneler;
        AdSoyad = adSoyadSifreli;
        Vaka = b.Vaka;
        VakaAdi = Kirp(b.VakaAdi, UzunMetinMaxLength);
        RaporDurumu = Kirp(b.RaporDurumu, UzunMetinMaxLength);
        PoliklinikTarihi = b.PoliklinikTarihi;
        AyaktaBaslama = b.AyaktaBaslama;
        AyaktaBitis = b.AyaktaBitis;
        YatarakBaslama = b.YatarakBaslama;
        YatarakBitis = b.YatarakBitis;
        IsbasiKontrol = b.IsbasiKontrol;
        SonGorulme = zaman;
    }

    private static string? Kirp(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}

/// <summary>SGK'dan okunan rapor alanları (düz metin, yalnızca bellekte).</summary>
public sealed record ViziteRaporBilgisi(
    string MedulaRaporId,
    string? RaporTakipNo,
    string? RaporSiraNo,
    string? TcKimlikNo,
    string? AdSoyad,
    int? Vaka,
    string? VakaAdi,
    string? RaporDurumu,
    DateOnly? PoliklinikTarihi,
    DateOnly? AyaktaBaslama,
    DateOnly? AyaktaBitis,
    DateOnly? YatarakBaslama,
    DateOnly? YatarakBitis,
    DateOnly? IsbasiKontrol)
{
    public override string ToString() => $"{nameof(ViziteRaporBilgisi)} {{ MedulaRaporId = {MedulaRaporId}, kişisel alanlar gizli }}";
}
