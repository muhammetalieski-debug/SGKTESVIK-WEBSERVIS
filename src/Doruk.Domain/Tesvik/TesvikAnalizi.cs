using Doruk.Domain.Ortak;

namespace Doruk.Domain.Tesvik;

/// <summary>
/// Bir dönem için çalıştırılan teşvik analizi. Sonuçlar sisteme yüklenmiş APHB verisinden hesaplanır; SGK'ya
/// sorgu veya bildirim yapılmaz. Toplamlar dashboard için saklanır.
/// </summary>
public sealed class TesvikAnalizi : ITenantOwned
{
    private TesvikAnalizi() { }

    public TesvikAnalizi(Guid tenantId, int donem, Guid? baslatan, DateTimeOffset zaman)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        Donem = donem;
        BaslatanKullaniciId = baslatan;
        Zaman = zaman;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public int Donem { get; private set; }
    public Guid? BaslatanKullaniciId { get; private set; }
    public DateTimeOffset Zaman { get; private set; }
    public int IsyeriSayisi { get; set; }
    public int PersonelSayisi { get; set; }
    public int TesvikliPersonel { get; set; }
    public int UygunSayisi { get; set; }
    public int KontrolBekleyen { get; set; }
    public decimal MevcutToplam { get; set; }
    public decimal OnerilenToplam { get; set; }

    /// <summary>Uygun önerilerde mevcut kanuna göre ilave kazanç (kaçırılan teşvik).</summary>
    public decimal KacirilanToplam { get; set; }

    /// <summary>Kontrol bekleyen önerilerin olası ilave kazancı (doğrulanana kadar kazanç sayılmaz).</summary>
    public decimal BekleyenPotansiyel { get; set; }

    /// <summary>İşyeri bazındaki desteklerden uygun olanların toplamı (asgari ücret desteği, Ek 4).</summary>
    public decimal IsyeriDestekToplami { get; set; }

    public int SureMs { get; set; }
}

/// <summary>Analizin personel satırı (rapor). Kişisel veri içermez: personel kaydına kimlikle bağlanır.</summary>
public sealed class TesvikAnalizSatiri : ITenantOwned
{
    public const int GerekceMaxLength = 1000;

    private TesvikAnalizSatiri() { }

    public TesvikAnalizSatiri(Guid tenantId, Guid analizId, Guid isyeriId, Guid personelId)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        AnalizId = analizId;
        IsyeriId = isyeriId;
        PersonelId = personelId;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid AnalizId { get; private set; }
    public Guid IsyeriId { get; private set; }
    public Guid PersonelId { get; private set; }
    public int PrimGunu { get; set; }
    public decimal Pek { get; set; }
    public string? MevcutKanun { get; set; }
    public decimal? MevcutTutar { get; set; }
    public string? OnerilenKanun { get; set; }
    public decimal OnerilenTutar { get; set; }
    public decimal IlaveKazanc { get; set; }

    /// <summary>"Uygun", "KontrolBekliyor", "UygunDegil".</summary>
    public string Durum { get; set; } = string.Empty;

    public string Gerekce { get; set; } = string.Empty;
    public int? KalanSureAy { get; set; }

    /// <summary>Bütün teşvik seçeneklerinin hesap ayrıntısı (JSON).</summary>
    public string Secenekler { get; set; } = "[]";
}

/// <summary>Analizin işyeri satırı: toplamlar ve işyeri bazındaki destekler.</summary>
public sealed class TesvikAnalizIsyeri : ITenantOwned
{
    private TesvikAnalizIsyeri() { }

    public TesvikAnalizIsyeri(Guid tenantId, Guid analizId, Guid isyeriId)
    {
        TenantId = tenantId;
        AnalizId = analizId;
        IsyeriId = isyeriId;
    }

    public Guid TenantId { get; private set; }
    public Guid AnalizId { get; private set; }
    public Guid IsyeriId { get; private set; }
    public int PersonelSayisi { get; set; }
    public decimal? AltiAylikOrtalama { get; set; }
    public int IlaveKontenjan { get; set; }
    public decimal MevcutToplam { get; set; }
    public decimal OnerilenToplam { get; set; }
    public decimal KacirilanToplam { get; set; }
    public decimal DestekToplami { get; set; }

    /// <summary>İşyeri bazındaki destek sonuçları (JSON).</summary>
    public string Destekler { get; set; } = "[]";
}
