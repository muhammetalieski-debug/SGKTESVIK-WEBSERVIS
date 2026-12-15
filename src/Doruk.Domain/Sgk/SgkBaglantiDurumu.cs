using Doruk.Domain.Ortak;

namespace Doruk.Domain.Sgk;

/// <summary>
/// Bir işyerinin bir SGK servisine son bağlantı denemesi ve hatalı şifre sayacı. SGK hesabının yanlışlıkla
/// kilitlenmemesi için arka arkaya <see cref="KilitEsigi"/> hatalı şifreden sonra test, kasadaki bilgiler
/// değişene kadar durdurulur.
/// </summary>
public sealed class SgkBaglantiDurumu : ITenantOwned
{
    public const int KilitEsigi = 2;

    private SgkBaglantiDurumu() { }

    public SgkBaglantiDurumu(Guid tenantId, Guid isyeriId, SgkServisi servis)
    {
        TenantId = tenantId;
        IsyeriId = isyeriId;
        Servis = servis;
    }

    public Guid TenantId { get; private set; }
    public Guid IsyeriId { get; private set; }
    public SgkServisi Servis { get; private set; }
    public DateTimeOffset? SonDenemeZamani { get; private set; }
    public BaglantiSonucu? SonSonuc { get; private set; }
    public string? SonSgkHataKodu { get; private set; }
    public int ArdisikHataliKimlik { get; private set; }

    /// <summary>Kilidin başladığı an; kasadaki bilgiler bundan sonra değişirse kilit kalkar.</summary>
    public DateTimeOffset? KilitZamani { get; private set; }

    public uint Surum { get; private set; }

    /// <summary>Kilit hâlâ geçerli mi? Kimlik bilgileri kilitten sonra güncellendiyse değildir.</summary>
    public bool Kilitli(DateTimeOffset kimlikGuncellemeZamani) => KilitZamani is { } k && kimlikGuncellemeZamani <= k;

    /// <summary>Denemenin başladığını işaretler (eşzamanlı ikinci deneme sürüm çakışmasıyla reddedilir).</summary>
    public void DenemeBaslat(DateTimeOffset zaman, DateTimeOffset kimlikGuncellemeZamani)
    {
        if (KilitZamani is { } k && kimlikGuncellemeZamani > k)
        {
            // Kilitten sonra bilgiler değişti: sayaç sıfırlanır.
            KilitZamani = null;
            ArdisikHataliKimlik = 0;
        }

        SonDenemeZamani = zaman;
    }

    public void SonucYaz(BaglantiSonucu sonuc, string? sgkHataKodu, DateTimeOffset zaman)
    {
        SonSonuc = sonuc;
        SonSgkHataKodu = sgkHataKodu;
        if (sonuc == BaglantiSonucu.HataliKimlik)
        {
            ArdisikHataliKimlik++;
            if (ArdisikHataliKimlik >= KilitEsigi)
            {
                KilitZamani = zaman;
            }
        }
        else if (sonuc == BaglantiSonucu.Basarili)
        {
            ArdisikHataliKimlik = 0;
            KilitZamani = null;
        }
    }
}
