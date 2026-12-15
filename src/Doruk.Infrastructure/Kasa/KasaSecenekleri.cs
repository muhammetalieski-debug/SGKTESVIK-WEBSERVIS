namespace Doruk.Infrastructure.Kasa;

/// <summary>Ana anahtarın (KEK) tutulduğu kasa.</summary>
public enum KasaSaglayici
{
    /// <summary>Yapılandırılmamış. Canlı ortamda veritabanıyla birlikte kullanılamaz.</summary>
    Yok,

    /// <summary>Windows DPAPI (makine kapsamı). IIS / Windows Server kurulumu.</summary>
    Dpapi,

    /// <summary>HashiCorp Vault Transit. Linux / Docker kurulumu.</summary>
    Vault,

    /// <summary>Yalnızca geliştirme ve test: anahtar yapılandırmadan okunur. Canlı ortamda reddedilir.</summary>
    Yerel,
}

/// <summary><c>Kasa</c> yapılandırma bölümü.</summary>
public sealed class KasaSecenekleri
{
    public const string Bolum = "Kasa";

    public KasaSaglayici Saglayici { get; set; }

    /// <summary>Firma veri anahtarlarının bellekte tutulma süresi.</summary>
    public int OnbellekDakika { get; set; } = 10;

    public VaultSecenekleri Vault { get; set; } = new();

    public YerelSecenekleri Yerel { get; set; } = new();

    public DpapiSecenekleri Dpapi { get; set; } = new();
}

public sealed class VaultSecenekleri
{
    /// <summary>Örn. <c>https://vault.ornek.local:8200</c>.</summary>
    public string? Adres { get; set; }

    /// <summary>Transit motorunun bağlandığı yol.</summary>
    public string TransitYolu { get; set; } = "transit";

    public string AnahtarAdi { get; set; } = "doruk-kek";

    /// <summary>Vault Enterprise ad alanı (isteğe bağlı).</summary>
    public string? AdAlani { get; set; }

    /// <summary>Doğrudan belirteç. Canlıda AppRole tercih edilir.</summary>
    public string? Token { get; set; }

    public string AppRoleYolu { get; set; } = "approle";

    public string? RoleId { get; set; }

    public string? SecretId { get; set; }
}

public sealed class YerelSecenekleri
{
    /// <summary>Base64, 32 bayt. Boşsa (yalnızca Development) her açılışta geçici anahtar üretilir.</summary>
    public string? Anahtar { get; set; }
}

public sealed class DpapiSecenekleri
{
    /// <summary>Ek entropi. Değiştirilirse mevcut veri anahtarları açılamaz.</summary>
    public string Entropi { get; set; } = "Doruk.Kasa.v1";
}
