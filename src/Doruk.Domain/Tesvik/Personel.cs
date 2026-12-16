using Doruk.Domain.Ortak;

namespace Doruk.Domain.Tesvik;

/// <summary>
/// İşyerinde çalışan sigortalı (kişisel veri). TC kimlik numarası ve ad soyad yalnızca şifreli saklanır;
/// eşleştirme için firma anahtarıyla üretilen tek yönlü indeks (HMAC) kullanılır. Teşvik şartlarına ilişkin bilgiler
/// <c>null</c> olabilir: bilinmeyen şart, sonucu "kontrol bekliyor" yapar.
/// </summary>
public sealed class Personel : ITenantOwned
{
    public const int IndeksLength = 64;

    private Personel() { }

    public Personel(Guid tenantId, Guid isyeriId, string tcIndeks, byte[] tcSifreli, string tcSonHaneler, byte[]? adSoyadSifreli, DateTimeOffset zaman)
    {
        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        IsyeriId = isyeriId;
        TcIndeks = tcIndeks;
        TcKimlikNo = tcSifreli;
        TcSonHaneler = tcSonHaneler;
        AdSoyad = adSoyadSifreli;
        OlusturmaZamani = zaman;
        GuncellemeZamani = zaman;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid IsyeriId { get; private set; }

    /// <summary>Firma anahtarıyla HMAC-SHA256 (hex); TC'nin kendisi değildir.</summary>
    public string TcIndeks { get; private set; } = string.Empty;

    public byte[] TcKimlikNo { get; private set; } = [];
    public string TcSonHaneler { get; private set; } = string.Empty;
    public byte[]? AdSoyad { get; private set; }

    public DateOnly? DogumTarihi { get; set; }

    /// <summary>"K" veya "E".</summary>
    public string? Cinsiyet { get; set; }

    public DateOnly? IseGiris { get; set; }
    public DateOnly? IstenCikis { get; set; }
    public bool? Engelli { get; set; }
    public bool? OncekiAltiAyIssiz { get; set; }
    public bool? IskurKayitli { get; set; }

    /// <summary>"Yok", "Myb" veya "MeslekiEgitim".</summary>
    public string? MeslekiBelge { get; set; }

    public bool? SosyalYardimHanesi { get; set; }
    public bool? Kapsam2828 { get; set; }
    public bool? ArgePersoneli { get; set; }
    public DateTimeOffset OlusturmaZamani { get; private set; }
    public DateTimeOffset GuncellemeZamani { get; private set; }

    public void AdGuncelle(byte[]? adSoyadSifreli)
    {
        if (adSoyadSifreli is not null)
        {
            AdSoyad = adSoyadSifreli;
        }
    }

    public void Guncellendi(DateTimeOffset zaman) => GuncellemeZamani = zaman;

    public static bool CinsiyetGecerli(string? c) => c is null or "K" or "E";

    public static bool BelgeGecerli(string? b) => b is null or "Yok" or "Myb" or "MeslekiEgitim";
}

/// <summary>Aylık prim ve hizmet belgesi (APHB) satırı: personelin bir dönemdeki bildirimi.</summary>
public sealed class HizmetKaydi : ITenantOwned
{
    private HizmetKaydi() { }

    public HizmetKaydi(Guid tenantId, Guid isyeriId, Guid personelId, int donem, string belgeTuru, string kanun, int primGunu, decimal pek, string kaynak, DateTimeOffset zaman)
    {
        if (donem is < 200001 or > 210012 || donem % 100 is < 1 or > 12)
        {
            throw new DomainException("Dönem yyyyMM biçiminde olmalıdır.");
        }

        if (primGunu is < 0 or > 31)
        {
            throw new DomainException("Prim günü 0–31 arasında olmalıdır.");
        }

        if (pek < 0)
        {
            throw new DomainException("Prime esas kazanç negatif olamaz.");
        }

        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        IsyeriId = isyeriId;
        PersonelId = personelId;
        Donem = donem;
        BelgeTuru = belgeTuru;
        Kanun = kanun;
        PrimGunu = primGunu;
        Pek = pek;
        Kaynak = kaynak;
        Zaman = zaman;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid IsyeriId { get; private set; }
    public Guid PersonelId { get; private set; }

    /// <summary>yyyyMM.</summary>
    public int Donem { get; private set; }

    public string BelgeTuru { get; private set; } = string.Empty;

    /// <summary>5 haneli kanun numarası; teşviksiz satırda "00000".</summary>
    public string Kanun { get; private set; } = string.Empty;

    public int PrimGunu { get; private set; }
    public decimal Pek { get; private set; }
    public string? EksikGunNedeni { get; set; }

    /// <summary>Verinin geldiği yer: "APHB_DOSYA" (kullanıcının SGK'dan indirdiği dosya) veya "ELLE".</summary>
    public string Kaynak { get; private set; } = string.Empty;

    public DateTimeOffset Zaman { get; private set; }

    public void Guncelle(int primGunu, decimal pek, string kaynak, DateTimeOffset zaman)
    {
        PrimGunu = primGunu;
        Pek = pek;
        Kaynak = kaynak;
        Zaman = zaman;
    }
}

/// <summary>
/// İşyerinin teşvik şartlarını etkileyen, kullanıcı tarafından girilen bilgileri. Boş alan "bilinmiyor" demektir.
/// </summary>
public sealed class IsyeriTesvikProfili : ITenantOwned
{
    private IsyeriTesvikProfili() { }

    public IsyeriTesvikProfili(Guid tenantId, Guid isyeriId)
    {
        TenantId = tenantId;
        IsyeriId = isyeriId;
    }

    public Guid TenantId { get; private set; }
    public Guid IsyeriId { get; private set; }
    public bool? ImalatSektoru { get; set; }
    public bool? Kamu { get; set; }
    public bool? IhaleIsi { get; set; }

    /// <summary>"Bilinmiyor", "Yok", "YapilandirilmisDuzenli", "AsgariUcretAltinda", "Var".</summary>
    public string BorcDurumu { get; set; } = "Bilinmiyor";

    public bool? KayitDisiTespit { get; set; }
    public decimal? KisaVadeOrani { get; set; }
    public DateOnly? IlkTescilTarihi { get; set; }
    public bool? TopluIsSozlesmesi { get; set; }
    public bool? LinyitTaskomuru { get; set; }

    /// <summary>"AzTehlikeli", "Tehlikeli", "CokTehlikeli".</summary>
    public string? TehlikeSinifi { get; set; }

    public bool? AgirIsKazasiSon3Yil { get; set; }
    public bool? IsgKatipSozlesmesi { get; set; }

    /// <summary>4447 Ek 4 teşvikinin uygulanmaya başladığı tarih (bilgi; SGK kaydı değildir).</summary>
    public DateOnly? Ek4Baslangic { get; set; }

    public DateTimeOffset? GuncellemeZamani { get; set; }
    public uint Surum { get; private set; }

    public static readonly string[] BorcDegerleri = ["Bilinmiyor", "Yok", "YapilandirilmisDuzenli", "AsgariUcretAltinda", "Var"];
    public static readonly string[] TehlikeDegerleri = ["AzTehlikeli", "Tehlikeli", "CokTehlikeli"];
}
