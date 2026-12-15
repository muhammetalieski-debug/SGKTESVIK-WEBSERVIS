using Microsoft.AspNetCore.Identity;

namespace Doruk.Infrastructure.Kimlik;

/// <summary>
/// Platform kullanıcısı. Süper yönetici hariç her kullanıcı tek bir kiracıya bağlıdır.
/// E-posta platform genelinde benzersizdir (giriş anahtarı).
/// </summary>
public sealed class Kullanici : IdentityUser<Guid>
{
    public const int AdSoyadMaxLength = 150;

    public Kullanici()
    {
        Id = Guid.CreateVersion7();
        SecurityStamp = Guid.NewGuid().ToString("N");
    }

    /// <summary>Süper yöneticide boştur.</summary>
    public Guid? TenantId { get; set; }

    public string AdSoyad { get; set; } = string.Empty;

    public bool Aktif { get; set; } = true;

    /// <summary>Yönetici tarafından verilen geçici parolayla ilk girişte parola değiştirilmelidir.</summary>
    public bool ParolaDegistirmeli { get; set; }

    public DateTimeOffset OlusturmaZamani { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? SonGirisZamani { get; set; }
}

public sealed class Rol : IdentityRole<Guid>
{
    public Rol() => Id = Guid.CreateVersion7();

    public Rol(string ad) : this()
    {
        Name = ad;
        NormalizedName = ad.ToUpperInvariant();
    }
}

/// <summary>Şartnamedeki beş rol. Rol adları kimlik bilgisindeki (claim) değerlerdir.</summary>
public static class Roller
{
    public const string SuperYonetici = "SuperYonetici";
    public const string KiraciYoneticisi = "KiraciYoneticisi";
    public const string Uzman = "Uzman";
    public const string Onaylayici = "Onaylayici";
    public const string Goruntuleyici = "Goruntuleyici";

    public static readonly IReadOnlyList<string> Tumu = [SuperYonetici, KiraciYoneticisi, Uzman, Onaylayici, Goruntuleyici];

    /// <summary>Kiracı kullanıcılarına verilebilecek roller (süper yönetici kiracıya bağlı olamaz).</summary>
    public static readonly IReadOnlyList<string> KiraciRolleri = [KiraciYoneticisi, Uzman, Onaylayici, Goruntuleyici];
}
