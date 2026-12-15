using Doruk.Domain.Ortak;

namespace Doruk.Domain.Kiracilar;

/// <summary>Kiracı altındaki işveren şirket. Bir şirketin birden fazla SGK işyeri olabilir.</summary>
public sealed class Company : ITenantOwned
{
    public const int UnvanMaxLength = 250;

    private Company() { }

    public Company(Guid tenantId, string unvan, string vergiNo)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        Guncelle(unvan, vergiNo);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Unvan { get; private set; } = string.Empty;

    /// <summary>Tüzel kişide 10 haneli VKN, gerçek kişide 11 haneli TCKN. Yalnızca biçim denetlenir.</summary>
    public string VergiNo { get; private set; } = string.Empty;

    public uint Surum { get; private set; }

    public void Guncelle(string unvan, string vergiNo)
    {
        Unvan = Metin.Zorunlu(unvan, "Unvan", UnvanMaxLength);
        var vn = Metin.SadeceRakam(vergiNo);
        if (vn.Length is not (10 or 11) || !vn.All(char.IsAsciiDigit))
        {
            throw new DomainException("Vergi numarası 10 (VKN) veya 11 (TCKN) haneli olmalıdır.");
        }

        VergiNo = vn;
    }
}
