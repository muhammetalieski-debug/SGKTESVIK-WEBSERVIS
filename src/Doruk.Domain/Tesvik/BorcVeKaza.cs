using Doruk.Domain.Ortak;

namespace Doruk.Domain.Tesvik;

/// <summary>
/// SGK prim borcu kaydı. Şimdilik kullanıcı elle veya Excel'den girer (kaynak ELLE / EXCEL); SGK'dan canlı borç
/// sorgusu e-Bildirge / İşveren Sistemi incelemesi yapılana kadar YOK. Ana işveren ve alt işverenler (taşeronlar)
/// sicil numarasıyla ilişkilendirilir.
/// </summary>
public sealed class SgkBorcKaydi : ITenantOwned
{
    public const int MetinMaxLength = 500;
    public static readonly string[] Turler = ["Prim", "IssizlikPrimi", "GecikmeCezasi", "IdariParaCezasi", "Diger"];
    public static readonly string[] Kaynaklar = ["ELLE", "EXCEL"];

    public SgkBorcKaydi(Guid tenantId, Guid isyeriId, string tur, decimal tutar, DateOnly vade, string kaynak, Guid? kullaniciId, DateTimeOffset zaman)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        IsyeriId = isyeriId;
        KullaniciId = kullaniciId;
        OlusturmaZamani = zaman;
        Kaynak = Kaynaklar.Contains(kaynak) ? kaynak : throw new DomainException("Kaynak ELLE veya EXCEL olmalıdır.");
        Guncelle(tur, tutar, vade, null, false, null, null, zaman);
    }

    private SgkBorcKaydi()
    {
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid IsyeriId { get; private set; }

    public string Tur { get; private set; } = string.Empty;

    /// <summary>Borcun ait olduğu dönem (yyyyMM); bilinmiyorsa boş.</summary>
    public int? Donem { get; private set; }

    public decimal Tutar { get; private set; }

    public DateOnly Vade { get; private set; }

    /// <summary>Yapılandırılmış / taksitlendirilmiş ve düzenli ödeniyor.</summary>
    public bool Yapilandirildi { get; private set; }

    public DateOnly? OdemeTarihi { get; private set; }

    public string? Aciklama { get; private set; }

    public string Kaynak { get; private set; } = string.Empty;

    public Guid? KullaniciId { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public bool Acik => OdemeTarihi is null;

    public void Guncelle(string tur, decimal tutar, DateOnly vade, int? donem, bool yapilandirildi, DateOnly? odeme, string? aciklama, DateTimeOffset zaman)
    {
        Tur = Turler.Contains(tur) ? tur : throw new DomainException($"Borç türü şunlardan biri olmalıdır: {string.Join(", ", Turler)}.");
        if (tutar is <= 0 or > 1_000_000_000_000m)
        {
            throw new DomainException("Borç tutarı sıfırdan büyük olmalıdır.");
        }

        if (donem is { } d && (d / 100 < 2000 || d % 100 is < 1 or > 12))
        {
            throw new DomainException("Dönem yyyyAA biçiminde olmalıdır.");
        }

        Tutar = decimal.Round(tutar, 2);
        Vade = vade;
        Donem = donem;
        Yapilandirildi = yapilandirildi;
        OdemeTarihi = odeme;
        Aciklama = aciklama is null ? null : Metin.Istege(aciklama, "Açıklama", MetinMaxLength);
        GuncellemeZamani = zaman;
    }
}

/// <summary>
/// İş kazası kaydı ve SGK'ya bildirim takibi. Kazazede, sisteme yüklenmiş personelden seçilir (kişisel veri ayrıca
/// tutulmaz). Bildirimin kendisi SGK'nın e-Bildirim uygulamasından yapılır; DORUK bildirim GÖNDERMEZ, yalnızca süreyi izler.
/// </summary>
public sealed class IsKazasi : ITenantOwned
{
    public const int MetinMaxLength = 1000;
    public static readonly string[] Sonuclar = ["Yaralanma", "GeciciIsGoremezlik", "SurekliIsGoremezlik", "Olum"];

    public IsKazasi(Guid tenantId, Guid isyeriId, Guid? personelId, DateTimeOffset kazaZamani, string sonuc, Guid? kullaniciId, DateTimeOffset zaman)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        IsyeriId = isyeriId;
        KullaniciId = kullaniciId;
        OlusturmaZamani = zaman;
        Guncelle(personelId, kazaZamani, sonuc, null, null, null, zaman);
    }

    private IsKazasi()
    {
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid IsyeriId { get; private set; }

    public Guid? PersonelId { get; private set; }

    public DateTimeOffset KazaZamani { get; private set; }

    public string Sonuc { get; private set; } = string.Empty;

    /// <summary>SGK'ya bildirildiği tarih (kullanıcı girer); boşsa bildirilmedi.</summary>
    public DateOnly? BildirimTarihi { get; private set; }

    public string? BildirimNo { get; private set; }

    public string? Aciklama { get; private set; }

    public Guid? KullaniciId { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    /// <summary>4447 Ek 4 açısından ağır kaza: ölümlü veya sürekli iş göremezlikle sonuçlanan.</summary>
    public bool Agir => Sonuc is "Olum" or "SurekliIsGoremezlik";

    public void Guncelle(Guid? personelId, DateTimeOffset kazaZamani, string sonuc, DateOnly? bildirim, string? bildirimNo, string? aciklama, DateTimeOffset zaman)
    {
        Sonuc = Sonuclar.Contains(sonuc) ? sonuc : throw new DomainException($"Sonuç şunlardan biri olmalıdır: {string.Join(", ", Sonuclar)}.");
        if (kazaZamani > zaman.AddMinutes(5))
        {
            throw new DomainException("Kaza zamanı gelecekte olamaz.");
        }

        if (bildirim is { } b && b < DateOnly.FromDateTime(kazaZamani.Date))
        {
            throw new DomainException("Bildirim tarihi kaza tarihinden önce olamaz.");
        }

        PersonelId = personelId;
        KazaZamani = kazaZamani.ToUniversalTime();
        BildirimTarihi = bildirim;
        BildirimNo = bildirimNo is null ? null : Metin.Istege(bildirimNo, "Bildirim no", 50);
        Aciklama = aciklama is null ? null : Metin.Istege(aciklama, "Açıklama", MetinMaxLength);
        GuncellemeZamani = zaman;
    }
}
