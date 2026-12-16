namespace Doruk.RuleEngine.Tesvik;

/// <summary>06111 süresini belirleyen mesleki belge durumu.</summary>
public enum MeslekiBelge
{
    /// <summary>Belge yok.</summary>
    Yok,

    /// <summary>Mesleki Yeterlilik Belgesi.</summary>
    Myb,

    /// <summary>Mesleki ve teknik eğitim veren orta/yüksek öğretim ya da İŞKUR işgücü yetiştirme kursu.</summary>
    MeslekiEgitim,
}

public enum Cinsiyet
{
    Kadin,
    Erkek,
}

/// <summary>İşverenin SGK borç durumu (teşvik şartı).</summary>
public enum BorcDurumu
{
    Bilinmiyor,
    Yok,

    /// <summary>Borç yapılandırılmış veya taksitlendirilmiş ve düzenli ödeniyor.</summary>
    YapilandirilmisDuzenli,

    /// <summary>Borç toplamı brüt asgari ücreti aşmıyor (5746 için yeterli).</summary>
    AsgariUcretAltinda,

    /// <summary>Vadesi geçmiş borç var.</summary>
    Var,
}

public enum TehlikeSinifi
{
    AzTehlikeli,
    Tehlikeli,
    CokTehlikeli,
}

/// <summary>
/// İşyerinin teşvik şartlarını etkileyen bilgileri. <c>null</c> = bilinmiyor; bilinmeyen şart sonucu "kontrol bekliyor" yapar.
/// </summary>
public sealed record IsyeriBilgisi
{
    public bool? ImalatSektoru { get; init; }

    /// <summary>5335 m.30/2 kapsamında kamu kurumu.</summary>
    public bool? Kamu { get; init; }

    /// <summary>2886/4734 kapsamında ihale (alım/yapım) işi.</summary>
    public bool? IhaleIsi { get; init; }

    public bool AltIsveren { get; init; }

    public BorcDurumu Borc { get; init; } = BorcDurumu.Bilinmiyor;

    /// <summary>Kayıt dışı veya sahte sigortalı tespiti.</summary>
    public bool? KayitDisiTespit { get; init; }

    /// <summary>İşyerine özgü kısa vadeli sigorta kolları işveren oranı; yoksa parametre tablosundaki varsayılan.</summary>
    public decimal? KisaVadeOrani { get; init; }

    public DateOnly? IlkTescilTarihi { get; init; }

    public bool? TopluIsSozlesmesi { get; init; }

    public bool? LinyitTaskomuru { get; init; }

    public TehlikeSinifi? Tehlike { get; init; }

    /// <summary>Son 3 yılda ölümlü veya sürekli iş göremezlikle sonuçlanan iş kazası.</summary>
    public bool? AgirIsKazasiSon3Yil { get; init; }

    /// <summary>İSG-KATİP'te onaylı ve devam eden İSG hizmet sözleşmesi.</summary>
    public bool? IsgKatipSozlesmesi { get; init; }

    /// <summary>4447 Ek 4 teşvikinin uygulanmaya başladığı tarih (şartların sağlandığı yılı izleyen 1 Ocak).</summary>
    public DateOnly? Ek4Baslangic { get; init; }

    /// <summary>İşverenin Türkiye genelinde çok tehlikeli sınıftaki işyerlerinde çalışan toplamı (hesaplanır).</summary>
    public int? IsverenCokTehlikeliCalisan { get; init; }

    /// <summary>06111 için: işe alım ayından önceki 6 ayın sigortalı sayısı ortalaması (dönem → ortalama).</summary>
    public Func<Donem, decimal?> AltiAylikOrtalama { get; init; } = _ => null;

    /// <summary>Dönemde işyerinden bildirilen sigortalı sayısı.</summary>
    public int DonemSigortaliSayisi { get; init; }
}

/// <summary>Personelin teşvik şartlarını etkileyen bilgileri. <c>null</c> = bilinmiyor.</summary>
public sealed record PersonelBilgisi
{
    public required Guid PersonelId { get; init; }

    public DateOnly? DogumTarihi { get; init; }

    public Cinsiyet? Cinsiyet { get; init; }

    public DateOnly? IseGiris { get; init; }

    public DateOnly? IstenCikis { get; init; }

    public bool? Engelli { get; init; }

    /// <summary>İşe alındığı tarihten önceki 6 ayda işsiz (06111).</summary>
    public bool? OncekiAltiAyIssiz { get; init; }

    public bool? IskurKayitli { get; init; }

    public MeslekiBelge? Belge { get; init; }

    /// <summary>Nakdi düzenli sosyal yardım alan hanede (03294).</summary>
    public bool? SosyalYardimHanesi { get; init; }

    /// <summary>2828 Ek 1 kapsamında (sosyal hizmetlerden yararlanan çocuk).</summary>
    public bool? Kapsam2828 { get; init; }

    /// <summary>Ar-Ge/tasarım/destek personeli veya 4691 Geç.2 kapsamında GV'den istisna personel.</summary>
    public bool? ArgePersoneli { get; init; }

    /// <summary>Bir önceki yıl (asgari ücret desteği için) en düşük günlük PEK; yoksa bilinmiyor.</summary>
    public decimal? OncekiYilEnDusukGunlukPek { get; init; }

    /// <summary>Kanun koduna göre daha önce yararlanılan ay sayısı (bilinmiyorsa işe girişten itibaren sayılır).</summary>
    public IReadOnlyDictionary<string, int> KullanilanAy { get; init; } = new Dictionary<string, int>();
}

/// <summary>Personelin bir dönemdeki hizmet bildirimi (APHB satırı).</summary>
public sealed record HizmetBilgisi(
    Donem Donem,
    int PrimGunu,
    decimal Pek,
    string? BelgeTuru,
    string? MevcutKanun);
