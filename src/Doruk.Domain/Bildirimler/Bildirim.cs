using Doruk.Domain.Ortak;

namespace Doruk.Domain.Bildirimler;

/// <summary>Uygulama içi bildirim. Şifre veya kişisel veri içermez.</summary>
public sealed class Bildirim : ITenantOwned
{
    public const int TurMaxLength = 50;
    public const int BaslikMaxLength = 200;
    public const int MesajMaxLength = 1000;

    private Bildirim() { }

    public Bildirim(Guid tenantId, Guid kullaniciId, string tur, string baslik, string mesaj, Guid? isyeriId, DateTimeOffset zaman)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        KullaniciId = kullaniciId;
        Tur = Kirp(tur, TurMaxLength);
        Baslik = Kirp(baslik, BaslikMaxLength);
        Mesaj = Kirp(mesaj, MesajMaxLength);
        IsyeriId = isyeriId;
        OlusturmaZamani = zaman;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid KullaniciId { get; private set; }
    public string Tur { get; private set; } = string.Empty;
    public string Baslik { get; private set; } = string.Empty;
    public string Mesaj { get; private set; } = string.Empty;
    public Guid? IsyeriId { get; private set; }
    public DateTimeOffset OlusturmaZamani { get; private set; }
    public DateTimeOffset? OkunmaZamani { get; private set; }

    public void Okundu(DateTimeOffset zaman) => OkunmaZamani ??= zaman;

    private static string Kirp(string s, int max) => s.Length <= max ? s : s[..max];
}
