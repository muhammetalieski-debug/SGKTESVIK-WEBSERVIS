namespace Doruk.Domain.Tesvik;

/// <summary>
/// Tarih bazlı mevzuat parametresi (oran, tutar, sınır, süre). Kiracıdan bağımsızdır; yalnızca süper yönetici ekler.
/// Eski satırlar silinmez: yeni dönem değeri yeni satır olarak eklenir, önceki satırın bitiş tarihi kapatılır.
/// </summary>
public sealed class MevzuatParametresi
{
    public const int AnahtarMaxLength = 80;
    public const int MetinMaxLength = 500;

    private MevzuatParametresi() { }

    public MevzuatParametresi(string anahtar, DateOnly baslangic, DateOnly? bitis, decimal deger, string dogrulama, string? kaynakUrl, string? aciklama, Guid? ekleyen, DateTimeOffset zaman)
    {
        Id = Guid.CreateVersion7();
        Anahtar = Ortak.Metin.Zorunlu(anahtar, "Anahtar", AnahtarMaxLength).ToUpperInvariant();
        if (bitis is { } b && b < baslangic)
        {
            throw new Ortak.DomainException("Bitiş tarihi başlangıçtan önce olamaz.");
        }

        Baslangic = baslangic;
        Bitis = bitis;
        Deger = deger;
        Dogrulama = MevzuatDogrulama.Gecerli(dogrulama);
        KaynakUrl = Kirp(kaynakUrl);
        Aciklama = Kirp(aciklama);
        EkleyenKullaniciId = ekleyen;
        Zaman = zaman;
    }

    public Guid Id { get; private set; }
    public string Anahtar { get; private set; } = string.Empty;
    public DateOnly Baslangic { get; private set; }
    public DateOnly? Bitis { get; private set; }
    public decimal Deger { get; private set; }

    /// <summary><see cref="MevzuatDogrulama"/> değerlerinden biri.</summary>
    public string Dogrulama { get; private set; } = MevzuatDogrulama.Dogrulanmadi;

    public string? KaynakUrl { get; private set; }
    public string? Aciklama { get; private set; }
    public Guid? EkleyenKullaniciId { get; private set; }
    public DateTimeOffset Zaman { get; private set; }

    /// <summary>Yeni dönem değeri eklenince önceki satır bir gün öncesinde kapatılır.</summary>
    public void Kapat(DateOnly yeniBaslangic)
    {
        if (Bitis is null || Bitis >= yeniBaslangic)
        {
            Bitis = yeniBaslangic.AddDays(-1);
        }
    }

    private static string? Kirp(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length > MetinMaxLength ? s.Trim()[..MetinMaxLength] : s.Trim();
}

/// <summary>Teşvik kataloğu kaydı (kiracıdan bağımsız). Formül adı <see cref="Yontem"/>, tarihler ve dayanak veridir.</summary>
public sealed class TesvikTanimiKaydi
{
    private TesvikTanimiKaydi() { }

    public TesvikTanimiKaydi(string kod, string ad, string yasalDayanak, string? kaynakUrl, string yontem, DateOnly uygulamaBaslangic, DateOnly? uygulamaBitis,
        DateOnly? iseGirisBaslangic, DateOnly? iseGirisBitis, bool ilaveIstihdam, bool isyeriBazinda, string dogrulama, string birlikteUygulanabilir, string? notlar, int sira)
    {
        Kod = kod;
        Ad = ad;
        YasalDayanak = yasalDayanak;
        KaynakUrl = kaynakUrl;
        Yontem = yontem;
        UygulamaBaslangic = uygulamaBaslangic;
        UygulamaBitis = uygulamaBitis;
        IseGirisBaslangic = iseGirisBaslangic;
        IseGirisBitis = iseGirisBitis;
        IlaveIstihdamGerekli = ilaveIstihdam;
        IsyeriBazinda = isyeriBazinda;
        Dogrulama = MevzuatDogrulama.Gecerli(dogrulama);
        BirlikteUygulanabilir = birlikteUygulanabilir;
        Notlar = notlar;
        Sira = sira;
    }

    public string Kod { get; private set; } = string.Empty;
    public string Ad { get; private set; } = string.Empty;
    public string YasalDayanak { get; private set; } = string.Empty;
    public string? KaynakUrl { get; private set; }
    public string Yontem { get; private set; } = string.Empty;
    public DateOnly UygulamaBaslangic { get; private set; }
    public DateOnly? UygulamaBitis { get; private set; }
    public DateOnly? IseGirisBaslangic { get; private set; }
    public DateOnly? IseGirisBitis { get; private set; }
    public bool IlaveIstihdamGerekli { get; private set; }
    public bool IsyeriBazinda { get; private set; }
    public string Dogrulama { get; private set; } = MevzuatDogrulama.Dogrulanmadi;

    /// <summary>Virgülle ayrılmış teşvik kodları.</summary>
    public string BirlikteUygulanabilir { get; private set; } = string.Empty;

    public string? Notlar { get; private set; }
    public int Sira { get; private set; }
}

public static class MevzuatDogrulama
{
    public const string Dogrulandi = "Dogrulandi";
    public const string Dogrulanmadi = "Dogrulanmadi";
    public const string Kaldirildi = "Kaldirildi";

    public static string Gecerli(string? d) => d is Dogrulandi or Dogrulanmadi or Kaldirildi
        ? d
        : throw new Ortak.DomainException("Doğrulama durumu Dogrulandi, Dogrulanmadi veya Kaldirildi olmalıdır.");
}
