using Doruk.Domain.Ortak;

namespace Doruk.Domain.Kiracilar;

public enum TenantType
{
    SirketGrubu = 1,
    MaliMusavirBurosu = 2,
    AltIsveren = 3,
    Diger = 9,
}

/// <summary>Platformu kullanan firma veya büro. Kiracılar arasında veri paylaşılmaz.</summary>
public sealed class Tenant
{
    public const int AdMaxLength = 200;

    private Tenant() { }

    public Tenant(string ad, TenantType tip)
    {
        Id = Guid.CreateVersion7();
        Guncelle(ad, tip, aktif: true);
        OlusturmaZamani = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }
    public string Ad { get; private set; } = string.Empty;
    public TenantType Tip { get; private set; }
    public bool Aktif { get; private set; }
    public DateTimeOffset OlusturmaZamani { get; private set; }
    public uint Surum { get; private set; }

    /// <summary>Açıksa kiracının tüm kullanıcıları iki aşamalı doğrulama (TOTP) kurmadan işlem yapamaz.</summary>
    public bool TotpZorunlu { get; private set; }

    public void TotpZorunluAyarla(bool zorunlu) => TotpZorunlu = zorunlu;

    public void Guncelle(string ad, TenantType tip, bool aktif)
    {
        Ad = Metin.Zorunlu(ad, nameof(Ad), AdMaxLength);
        if (!Enum.IsDefined(tip))
        {
            throw new DomainException("Kiracı tipi geçersiz.");
        }

        Tip = tip;
        Aktif = aktif;
    }
}
