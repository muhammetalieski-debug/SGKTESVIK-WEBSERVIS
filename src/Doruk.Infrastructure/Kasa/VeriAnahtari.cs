namespace Doruk.Infrastructure.Kasa;

/// <summary>
/// Firma (veya sistem) veri anahtarı. Anahtarın kendisi yalnızca kasadaki ana anahtarla sarılı hâlde saklanır.
/// <c>TenantId</c> boşsa sistem anahtarıdır (kiracısız kullanıcılar, oturum çerezi anahtarları).
/// Eski sürümler, onlarla şifrelenmiş veri okunabilsin diye silinmez.
/// </summary>
internal sealed class VeriAnahtari
{
    private VeriAnahtari() { }

    public VeriAnahtari(Guid? tenantId, int surum, string kasaTuru, byte[] sariliAnahtar, DateTimeOffset zaman)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        Surum = surum;
        KasaTuru = kasaTuru;
        SariliAnahtar = sariliAnahtar;
        Aktif = true;
        OlusturmaZamani = zaman;
    }

    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public int Surum { get; private set; }
    public string KasaTuru { get; private set; } = string.Empty;
    public byte[] SariliAnahtar { get; private set; } = [];
    public bool Aktif { get; private set; }
    public DateTimeOffset OlusturmaZamani { get; private set; }

    public void Pasiflestir() => Aktif = false;

    public void YenidenSarildi(byte[] sarili) => SariliAnahtar = sarili;
}
