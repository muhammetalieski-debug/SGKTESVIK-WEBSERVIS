namespace Doruk.RuleEngine.Tesvik;

/// <summary>
/// Mevzuat parametre tablosunun ve teşvik kataloğunun ilk içeriği (veritabanı migration'ı bu listeyi yazar).
/// Çalışma zamanında hesaplar her zaman veritabanındaki tablodan okunur; yeni dönem değerleri tabloya eklenir,
/// kod değişmez.
/// <para>
/// Kaynak: destekal.sgk.gov.tr teşvik sayfaları, 16.12.2026'da okundu (2026 örnek tablolarından: SPEK alt sınırı
/// 33.030 TL üzerinden toplam prim %38,75 = 12.799,13 TL; 06111 işveren payı %2 + %19,75; 5746 %2 + %9,875).
/// Resmî kaynakta okunamayan değerler <see cref="DogrulamaDurumu.Dogrulanmadi"/> işaretlidir.
/// </para>
/// </summary>
public static class MevzuatTohumu
{
    public const string Destekal = "https://destekal.sgk.gov.tr/#/destek/";
    private const string Aciklama2026 = Destekal + "1";

    private static readonly DateOnly Sgk2008 = new(2008, 10, 1);
    private static readonly DateOnly Yil2025 = new(2025, 1, 1);
    private static readonly DateOnly Son2025 = new(2025, 12, 31);
    private static readonly DateOnly Yil2026 = new(2026, 1, 1);
    private static readonly DateOnly Son2026 = new(2026, 12, 31);

    public static IReadOnlyList<ParametreDegeri> Parametreler { get; } =
    [
        new(ParametreAnahtari.AsgariUcretBrutAylik, Yil2026, Son2026, 33030.00m, DogrulamaDurumu.Dogrulandi, Aciklama2026),
        new(ParametreAnahtari.AsgariUcretBrutAylik, Yil2025, Son2025, 26005.50m, DogrulamaDurumu.Dogrulanmadi, null),
        new(ParametreAnahtari.SpekUstKat, Yil2026, null, 9m, DogrulamaDurumu.Dogrulandi, Aciklama2026),
        new(ParametreAnahtari.SpekUstKat, Yil2025, Son2025, 7.5m, DogrulamaDurumu.Dogrulanmadi, null),
        new(ParametreAnahtari.IsverenMyo, Yil2026, null, 0.12m, DogrulamaDurumu.Dogrulandi, Destekal + "6"),
        new(ParametreAnahtari.IsverenMyo, Sgk2008, Son2025, 0.11m, DogrulamaDurumu.Dogrulanmadi, null),
        new(ParametreAnahtari.IsverenGss, Sgk2008, null, 0.075m, DogrulamaDurumu.Dogrulandi, Destekal + "6"),
        new(ParametreAnahtari.IsverenKisaVadeVarsayilan, Sgk2008, null, 0.0225m, DogrulamaDurumu.Dogrulandi, Destekal + "6"),
        new(ParametreAnahtari.IsverenIssizlik, Sgk2008, null, 0.02m, DogrulamaDurumu.Dogrulandi, Destekal + "14"),
        new(ParametreAnahtari.SigortaliMyo, Sgk2008, null, 0.09m, DogrulamaDurumu.Dogrulandi, Aciklama2026),
        new(ParametreAnahtari.SigortaliGss, Sgk2008, null, 0.05m, DogrulamaDurumu.Dogrulandi, Aciklama2026),
        new(ParametreAnahtari.SigortaliIssizlik, Sgk2008, null, 0.01m, DogrulamaDurumu.Dogrulandi, Aciklama2026),
        new(ParametreAnahtari.Indirim5510Imalat, Sgk2008, null, 0.05m, DogrulamaDurumu.Dogrulandi, Destekal + "1"),
        new(ParametreAnahtari.Indirim5510ImalatDisi, Sgk2008, Son2025, 0.05m, DogrulamaDurumu.Dogrulandi, Destekal + "1"),
        new(ParametreAnahtari.Indirim5510ImalatDisi, Yil2026, null, 0.02m, DogrulamaDurumu.Dogrulandi, Destekal + "1"),
        new(ParametreAnahtari.AsgariUcretDestegiGunluk, Yil2026, Son2026, 42.33m, DogrulamaDurumu.Dogrulandi, Destekal + "16"),
        new(ParametreAnahtari.AsgariUcretDestegiEsik, Yil2026, Son2026, 1300m, DogrulamaDurumu.Dogrulandi, Destekal + "16"),
        new(ParametreAnahtari.AsgariUcretDestegiEsikTis, Yil2026, Son2026, 2600m, DogrulamaDurumu.Dogrulandi, Destekal + "16"),
        new(ParametreAnahtari.AsgariUcretDestegiEsikMaden, Yil2026, Son2026, 3467m, DogrulamaDurumu.Dogrulandi, Destekal + "16"),
        new(ParametreAnahtari.Ek4IssizlikIndirimi, new DateOnly(2019, 1, 1), null, 0.01m, DogrulamaDurumu.Dogrulandi, Destekal + "14"),
        new(ParametreAnahtari.Ek4AsgariCalisan, new DateOnly(2019, 1, 1), null, 10m, DogrulamaDurumu.Dogrulandi, Destekal + "14"),
        new(ParametreAnahtari.Ek4SureYil, new DateOnly(2019, 1, 1), null, 3m, DogrulamaDurumu.Dogrulandi, Destekal + "14"),
        new(ParametreAnahtari.IsKazasiBildirimIsGunu, new DateOnly(2008, 10, 1), null, 3m, DogrulamaDurumu.Dogrulandi,
            "https://www.mevzuat.gov.tr/mevzuat?MevzuatNo=5510&MevzuatTur=1&MevzuatTertip=5"),
        new(ParametreAnahtari.Sure02828Ay, new DateOnly(2014, 2, 19), null, 60m, DogrulamaDurumu.Dogrulandi, Destekal + "11"),
        new(ParametreAnahtari.ArgeDestekPersoneliOrani, new DateOnly(2008, 3, 12), null, 0.10m, DogrulamaDurumu.Dogrulandi, Destekal + "9"),
        .. Sure06111(),
    ];

    private static IEnumerable<ParametreDegeri> Sure06111()
    {
        var bas = new DateOnly(2011, 3, 1);
        var url = Destekal + "6";
        (bool Gk, MeslekiBelge Belge, bool Iskur, int Ay)[] sureler =
        [
            (true, MeslekiBelge.Myb, false, 48),
            (true, MeslekiBelge.Myb, true, 54),
            (true, MeslekiBelge.MeslekiEgitim, false, 36),
            (true, MeslekiBelge.MeslekiEgitim, true, 42),
            (true, MeslekiBelge.Yok, false, 24),
            (true, MeslekiBelge.Yok, true, 30),
            (false, MeslekiBelge.Myb, false, 24),
            (false, MeslekiBelge.Myb, true, 30),
            (false, MeslekiBelge.MeslekiEgitim, false, 24),
            (false, MeslekiBelge.MeslekiEgitim, true, 30),
            (false, MeslekiBelge.Yok, true, 6),
        ];
        return sureler.Select(s => new ParametreDegeri(ParametreAnahtari.Sure06111(s.Gk, s.Belge, s.Iskur), bas, null, s.Ay, DogrulamaDurumu.Dogrulandi, url));
    }

    private const string TekKanun = "Aynı APHB satırında tek kanun numarası seçilir; personel bazındaki diğer teşviklerle birlikte uygulanmaz.";

    public static IReadOnlyList<TesvikTanimi> Katalog { get; } =
    [
        new("05510", "2/5 puanlık prim indirimi", "5510 s.K. m.81/1-ı; 2008/93, 2011/45, 2026/1 Genelgeler", Destekal + "1",
            HesapYontemi.PuanIndirimi, Sgk2008, null, null, null, false, false, DogrulamaDurumu.Dogrulandi, [],
            "2026'dan itibaren imalat dışı 2, imalat 5 puan. SGDP'ye tabi çalışanlar yararlanamaz. " + TekKanun),
        new("06111", "Genç, kadın ve mesleki belge sahibi istihdamı", "4447 s.K. Geçici 10; 2011/45 Genelge", Destekal + "6",
            HesapYontemi.IsverenPayiTamami, new DateOnly(2011, 3, 1), null, new DateOnly(2011, 3, 1), Son2026, true, false,
            DogrulamaDurumu.Dogrulandi, [],
            "18 yaş üstü, önceki 6 ay işsiz, işe alındığı aydan önceki 6 ayın ortalama sigortalı sayısına ilave. Süre 6–54 ay. " +
            "İlave istihdam kontenjanının hesap yöntemi DOĞRULANMADI (yaklaşık: dönem sigortalı sayısı − ortalama). " + TekKanun),
        new("14857", "Engelli istihdamı", "4857 s.K. m.30; 2008/77 Genelge", Destekal + "8",
            HesapYontemi.IsverenPayiAltSinirPuanGercek, new DateOnly(2008, 7, 1), null, null, null, false, false,
            DogrulamaDurumu.Dogrulandi, [], "Özel sektör; işveren hissesi SPEK alt sınırından, 5510 indirimi gerçek PEK'ten. Süre sınırı yok. " + TekKanun),
        new("05746", "Ar-Ge / tasarım teşviki", "5746 s.K. m.3; 2008/85, 2009/21 Genelgeler", Destekal + "9",
            HesapYontemi.IsverenPayiYarisi, new DateOnly(2008, 3, 12), new DateOnly(2028, 12, 31), null, null, false, false,
            DogrulamaDurumu.Dogrulandi, [],
            "Ar-Ge/tasarım ve destek personeli (Ar-Ge personelinin %10'u) ile 4691 Geç.2 kapsamında GV'den istisna personel. " +
            "Alt işverenler ve özel bina inşaatı yararlanamaz. Borç brüt asgari ücreti aşmamalı. " + TekKanun),
        new("15746", "Ar-Ge / tasarım teşviki (15746)", "5746 s.K. m.3", Destekal + "22",
            HesapYontemi.Hesaplanmaz, new DateOnly(2008, 3, 12), new DateOnly(2028, 12, 31), null, null, false, false,
            DogrulamaDurumu.Dogrulanmadi, [], "05746'dan farkı (hangi hallerde seçileceği) DOĞRULANMADI; hesaplanmaz."),
        new("02828", "Sosyal hizmetlerden yararlanan çocuklar", "2828 s.K. Ek 1; 2018/7 Genelge", Destekal + "11",
            HesapYontemi.TumPrimlerAltSinir, new DateOnly(2014, 2, 19), null, new DateOnly(2014, 2, 19), null, false, false,
            DogrulamaDurumu.Dogrulandi, [], "SPEK alt sınırı üzerinden sigortalı ve işveren hisseleri ile işsizlik primi; her sigortalı için 5 yıl. " + TekKanun),
        new("03294", "Sosyal yardım alanların istihdamı", "3294 s.K. Ek 2", Destekal + "13",
            HesapYontemi.IsverenPayiAltSinir, new DateOnly(2016, 4, 26), null, new DateOnly(2016, 4, 26), null, false, false,
            DogrulamaDurumu.Dogrulanmadi, [],
            "SPEK alt sınırından işveren hissesi. Yararlanma süresi ve ilave istihdam şartı DOĞRULANMADI: sonuçlar kontrol bekler. " + TekKanun),
        new("AUD", "Asgari ücret desteği", "5510 s.K. Geçici 112; 2026/8 Genelge", Destekal + "16",
            HesapYontemi.GunlukSabitTutar, Yil2026, Son2026, null, null, false, true, DogrulamaDurumu.Dogrulandi, [],
            "İşyeri bazında: prim günü × günlük tutar, primlerden mahsup. Personel teşvikleriyle birlikteliği DOĞRULANMADI."),
        new("4447EK4", "Çok tehlikeli işyerlerinde işsizlik primi teşviki", "4447 s.K. Ek 4; RG 31.12.2018/30642 Tebliğ; 2023/18 Genelge", Destekal + "14",
            HesapYontemi.IssizlikIndirimi, new DateOnly(2019, 1, 1), null, null, null, false, true, DogrulamaDurumu.Dogrulandi, [],
            "İşsizlik sigortası işveren payı %2 yerine %1; şartlar sağlandıktan sonraki takvim yılından itibaren 3 yıl."),
        new("15921", "İşsizlik ödeneği alanların istihdamı", "4447 s.K. m.50", Destekal + "5",
            HesapYontemi.Hesaplanmaz, Sgk2008, null, null, null, false, false, DogrulamaDurumu.Dogrulanmadi, [],
            "Ayrıntılar okunamadı; hesaplanmaz."),
        new("06486", "Yurt dışına gönderilen sigortalılar", "5510 s.K. m.81/1-i", Destekal + "2",
            HesapYontemi.Hesaplanmaz, Sgk2008, null, null, null, false, false, DogrulamaDurumu.Dogrulanmadi, [], "Ayrıntılar okunamadı; hesaplanmaz."),
        new("16322", "Yatırım teşviki (16322/26322/36322)", "Yatırımlarda devlet yardımları", Destekal + "4",
            HesapYontemi.Hesaplanmaz, Sgk2008, null, null, null, false, false, DogrulamaDurumu.Dogrulanmadi, [],
            "Yatırım teşvik belgesine bağlı; ayrıntılar okunamadı, hesaplanmaz."),
        new("09903", "Yatırım teşviki (09903/19903)", "Yatırımlarda devlet yardımları", Destekal + "25",
            HesapYontemi.Hesaplanmaz, Sgk2008, null, null, null, false, false, DogrulamaDurumu.Dogrulanmadi, [],
            "Yatırım teşvik belgesine bağlı; ayrıntılar okunamadı, hesaplanmaz."),
        new("25225", "Kültür yatırım / girişim teşviki (25225/55225)", "5225 s.K.", Destekal + "10",
            HesapYontemi.Hesaplanmaz, Sgk2008, null, null, null, false, false, DogrulamaDurumu.Dogrulanmadi, [], "Ayrıntılar okunamadı; hesaplanmaz."),
        new("04691", "Teknokent (4691)", "4691 s.K. Geçici 2", Destekal + "9",
            HesapYontemi.Hesaplanmaz, Sgk2008, null, null, null, false, false, DogrulamaDurumu.Dogrulandi, ["05746"],
            "SGK prim desteği 5746 kapsamında (05746/15746) uygulanır; gelir ve damga vergisi istisnası bordro vergisidir, SGK teşviki değildir."),
        new("06661", "6661 asgari ücret desteği (eski)", "6661 s.K.", null,
            HesapYontemi.Hesaplanmaz, new DateOnly(2016, 1, 1), Son2025, null, null, false, true, DogrulamaDurumu.Kaldirildi, [],
            "Güncel karşılığı 5510 Geç.112 asgari ücret desteği (AUD). destekal.sgk.gov.tr güncel listesinde yok (16.12.2026)."),
        new("27103", "7103 ilave istihdam (17103/27103)", "4447 s.K. Geçici 19", null,
            HesapYontemi.Hesaplanmaz, new DateOnly(2018, 3, 1), Son2025, null, null, false, false, DogrulamaDurumu.Kaldirildi, [],
            "destekal.sgk.gov.tr güncel listesinde yok (16.12.2026); aktif gösterilmez. Bitiş tarihi DOĞRULANMADI."),
        new("07252", "7252 normalleşme desteği", "4447 s.K. Geçici 26", null,
            HesapYontemi.Hesaplanmaz, new DateOnly(2020, 7, 1), Son2025, null, null, false, false, DogrulamaDurumu.Kaldirildi, [],
            "destekal.sgk.gov.tr güncel listesinde yok (16.12.2026); aktif gösterilmez. Bitiş tarihi DOĞRULANMADI."),
        new("07256", "7256 istihdama dönüş desteği", "4447 s.K. Geçici 27", null,
            HesapYontemi.Hesaplanmaz, new DateOnly(2020, 12, 1), Son2025, null, null, false, false, DogrulamaDurumu.Kaldirildi, [],
            "destekal.sgk.gov.tr güncel listesinde yok (16.12.2026); aktif gösterilmez. Bitiş tarihi DOĞRULANMADI."),
    ];
}
