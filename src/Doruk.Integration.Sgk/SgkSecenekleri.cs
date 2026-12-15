namespace Doruk.Integration.Sgk;

/// <summary>Bir SGK servisinin bağlantı ayarları (<c>Sgk:Vizite</c>, <c>Sgk:IsverenSistemi</c>).</summary>
public sealed class SgkServisSecenekleri
{
    /// <summary>Kapalıysa bağlantı testi SGK'yı hiç çağırmaz. Varsayılan kapalı.</summary>
    public bool Etkin { get; set; }

    /// <summary>Servis adresi. Resmî kaynaktan doğrulanmış adres girilmelidir; uygulama adres tahmin etmez.</summary>
    public Uri? Adres { get; set; }

    /// <summary>Tek denemenin zaman aşımı (saniye).</summary>
    public int DenemeZamanAsimiSaniye { get; set; } = 20;

    /// <summary>Yeniden denemeler dahil toplam süre sınırı (saniye).</summary>
    public int ToplamZamanAsimiSaniye { get; set; } = 60;
}

public sealed class SgkSecenekleri
{
    public const string Bolum = "Sgk";

    public SgkServisSecenekleri Vizite { get; set; } = new();

    public SgkServisSecenekleri IsverenSistemi { get; set; } = new();
}
