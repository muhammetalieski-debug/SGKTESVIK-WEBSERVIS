using Doruk.Domain.Ortak;

namespace Doruk.Domain.Isyerleri;

/// <summary>SGK işyeri. Teşvik, vizite ve kimlik bilgisi kayıtları işyerine bağlanır.</summary>
public sealed class Workplace : ITenantOwned
{
    public const int UnvanMaxLength = 250;

    private Workplace() { }

    public Workplace(Guid tenantId, Guid companyId, SicilNo sicilNo, string unvan)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        CompanyId = companyId;
        Guncelle(sicilNo, unvan, aktif: true);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid CompanyId { get; private set; }

    /// <summary>26 haneli sicil numarası (yalnızca rakam).</summary>
    public string SicilNo { get; private set; } = string.Empty;

    /// <summary>Muhtasar dosyasıyla eşleştirme için; sicil numarasından türetilir ve indekslenir.</summary>
    public string MuhtasarAnahtari { get; private set; } = string.Empty;

    public string Unvan { get; private set; } = string.Empty;
    public bool AltIsverenMi { get; private set; }
    public bool Aktif { get; private set; }
    public uint Surum { get; private set; }

    public SicilNo Sicil => Isyerleri.SicilNo.Parse(SicilNo);

    public void Guncelle(SicilNo sicilNo, string unvan, bool aktif)
    {
        ArgumentNullException.ThrowIfNull(sicilNo);
        SicilNo = sicilNo.Deger;
        MuhtasarAnahtari = sicilNo.MuhtasarAnahtari;
        AltIsverenMi = sicilNo.AltIsverenMi;
        Unvan = Metin.Zorunlu(unvan, "Unvan", UnvanMaxLength);
        Aktif = aktif;
    }
}
