namespace Doruk.RuleEngine.Tesvik;

/// <summary>Bir personelin dönem girdisi.</summary>
public sealed record PersonelDonemGirdisi(PersonelBilgisi Personel, HizmetBilgisi Hizmet);

/// <summary>Bir personel için en avantajlı teşvik önerisi.</summary>
public sealed record PersonelOnerisi(
    Guid PersonelId,
    Donem Donem,
    int PrimGunu,
    decimal Pek,
    string? MevcutKanun,
    decimal? MevcutTutar,
    string? OnerilenKanun,
    decimal OnerilenTutar,
    decimal IlaveKazanc,
    SonucDurumu Durum,
    string Gerekce,
    int? KalanSureAy,
    IReadOnlyList<TesvikSecenegi> Secenekler);

/// <summary>İşyeri bazındaki bir destek (asgari ücret desteği, 4447 Ek 4).</summary>
public sealed record IsyeriDestegi(string Kod, string Ad, SonucDurumu Durum, decimal Tutar, int KapsananPersonel, IReadOnlyList<string> Gerekceler);

/// <summary>Bir işyerinin dönem sonucu.</summary>
public sealed record IsyeriDonemSonucu(
    Donem Donem,
    IReadOnlyList<PersonelOnerisi> Personeller,
    IReadOnlyList<IsyeriDestegi> Destekler,
    int IlaveIstihdamKontenjani)
{
    public decimal MevcutToplam => Personeller.Sum(p => p.MevcutTutar ?? 0m);

    public decimal OnerilenToplam => Personeller.Sum(p => p.Durum == SonucDurumu.Uygun ? p.OnerilenTutar : p.MevcutTutar ?? 0m);
}

/// <summary>
/// İşyeri ve dönem bazında en avantajlı teşvik seçimi.
/// <list type="number">
/// <item>Her personel için yürürlükteki bütün teşvikler ayrı ayrı hesaplanır.</item>
/// <item>Kontenjan gerektirmeyen en iyi uygun seçenek bulunur.</item>
/// <item>İlave istihdam şartlı teşvikler (06111) işyeri kontenjanına, ek kazancı en yüksek personelden başlanarak
/// dağıtılır (tek kontenjanda açgözlü dağıtım toplam kazancı en büyük yapar).</item>
/// <item>Eksik bilgi nedeniyle "kontrol bekliyor" olan daha avantajlı bir seçenek varsa personel uygun sayılmaz.</item>
/// </list>
/// </summary>
public sealed class EnAvantajliTesvik(TesvikHesaplayici hesaplayici)
{
    private static readonly System.Globalization.CultureInfo Tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");

    public IsyeriDonemSonucu Hesapla(Donem donem, IsyeriBilgisi isyeri, IReadOnlyList<PersonelDonemGirdisi> girdiler)
    {
        ArgumentNullException.ThrowIfNull(isyeri);
        ArgumentNullException.ThrowIfNull(girdiler);

        var ara = girdiler
            .Select(g => (Girdi: g, Secenekler: hesaplayici.Secenekler(g.Personel, g.Hizmet, isyeri).ToList()))
            .ToList();

        // İlave istihdam kontenjanı: dönem sigortalı sayısı − işe giriş ayından önceki 6 ay ortalaması.
        var adaylar = new List<(int Index, TesvikSecenegi Secenek, decimal Kazanc, int Kontenjan)>();
        for (var n = 0; n < ara.Count; n++)
        {
            var (g, secenekler) = ara[n];
            var enIyiNormal = EnIyi(secenekler.Where(s => !s.IlaveIstihdamGerekli && s.Durum == SonucDurumu.Uygun))?.Tutar ?? 0m;
            foreach (var s in secenekler.Where(s => s.IlaveIstihdamGerekli && s.Durum == SonucDurumu.Uygun))
            {
                var ortalama = g.Personel.IseGiris is { } giris ? isyeri.AltiAylikOrtalama(Donem.Tarihten(giris)) : null;
                var kontenjan = ortalama is { } o ? (int)Math.Max(0m, isyeri.DonemSigortaliSayisi - Math.Ceiling(o)) : 0;
                adaylar.Add((n, s, s.Tutar - enIyiNormal, kontenjan));
            }
        }

        var dagitilan = 0;
        var reddedilen = new HashSet<(int, string)>();
        foreach (var a in adaylar.OrderByDescending(a => a.Kazanc).ThenBy(a => a.Index))
        {
            if (a.Kazanc > 0 && dagitilan < a.Kontenjan)
            {
                dagitilan++;
            }
            else
            {
                reddedilen.Add((a.Index, a.Secenek.Kod));
            }
        }

        var oneriler = new List<PersonelOnerisi>(ara.Count);
        for (var n = 0; n < ara.Count; n++)
        {
            var (g, secenekler) = ara[n];
            for (var j = 0; j < secenekler.Count; j++)
            {
                var s = secenekler[j];
                if (reddedilen.Contains((n, s.Kod)))
                {
                    secenekler[j] = s with
                    {
                        Durum = SonucDurumu.UygunDegil,
                        Gerekceler = [.. s.Gerekceler, "Uygun değil: İlave istihdam kontenjanı yok veya başka personele daha yüksek kazançla ayrıldı"],
                    };
                }
            }

            oneriler.Add(Oneri(g, secenekler, isyeri));
        }

        var kontenjanOzet = adaylar.Count == 0 ? 0 : adaylar.Max(a => a.Kontenjan);
        return new IsyeriDonemSonucu(donem, oneriler, IsyeriDestekleri(donem, isyeri, girdiler), kontenjanOzet);
    }

    private PersonelOnerisi Oneri(PersonelDonemGirdisi g, List<TesvikSecenegi> secenekler, IsyeriBilgisi isyeri)
    {
        var h = g.Hizmet;
        var mevcutKod = TesvikHesaplayici.KanunKodu(h.MevcutKanun);
        var mevcut = hesaplayici.MevcutTutar(h, isyeri);
        var uygun = EnIyi(secenekler.Where(s => s.Durum == SonucDurumu.Uygun));
        var bekleyen = EnIyi(secenekler.Where(s => s.Durum == SonucDurumu.KontrolBekliyor));
        var taban = mevcut ?? 0m;

        if (bekleyen is not null && bekleyen.Tutar > Math.Max(uygun?.Tutar ?? 0m, taban))
        {
            var eksik = bekleyen.Gerekceler.Where(x => x.StartsWith("Kontrol bekliyor", StringComparison.Ordinal)).Take(3);
            return new PersonelOnerisi(g.Personel.PersonelId, h.Donem, h.PrimGunu, h.Pek, mevcutKod, mevcut, bekleyen.Kod,
                bekleyen.Tutar, bekleyen.Tutar - taban, SonucDurumu.KontrolBekliyor,
                $"{bekleyen.Kod} daha avantajlı olabilir; {string.Join("; ", eksik)}", bekleyen.KalanSureAy, secenekler);
        }

        if (uygun is null || uygun.Tutar <= taban)
        {
            var neden = uygun is null
                ? mevcutKod is null ? "Uygun teşvik bulunamadı" : "Mevcut kanundan daha avantajlı uygun teşvik bulunamadı"
                : "Mevcut kanun en avantajlı";
            var mevcutSecenek = secenekler.FirstOrDefault(s => s.Kod == mevcutKod);
            return new PersonelOnerisi(g.Personel.PersonelId, h.Donem, h.PrimGunu, h.Pek, mevcutKod, mevcut, mevcutKod,
                taban, 0m, mevcutKod is null && uygun is null ? SonucDurumu.UygunDegil : SonucDurumu.Uygun,
                mevcut is null && mevcutKod is not null ? $"{neden}; mevcut kanun ({mevcutKod}) tutarı hesaplanamadı" : neden,
                mevcutSecenek?.KalanSureAy, secenekler);
        }

        return new PersonelOnerisi(g.Personel.PersonelId, h.Donem, h.PrimGunu, h.Pek, mevcutKod, mevcut, uygun.Kod,
            uygun.Tutar, uygun.Tutar - taban, SonucDurumu.Uygun,
            uygun.Kod == mevcutKod ? "Mevcut kanun en avantajlı" : $"{uygun.Kod} şartları sağlanıyor",
            uygun.KalanSureAy, secenekler);
    }

    private static TesvikSecenegi? EnIyi(IEnumerable<TesvikSecenegi> s) =>
        s.OrderByDescending(x => x.Tutar).ThenBy(x => x.Kod, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>İşyeri bazındaki destekler: 5510 Geç.112 asgari ücret desteği ve 4447 Ek 4.</summary>
    public IReadOnlyList<IsyeriDestegi> IsyeriDestekleri(Donem donem, IsyeriBilgisi isyeri, IReadOnlyList<PersonelDonemGirdisi> girdiler)
    {
        ArgumentNullException.ThrowIfNull(isyeri);
        ArgumentNullException.ThrowIfNull(girdiler);
        var sonuc = new List<IsyeriDestegi>();
        foreach (var t in hesaplayici.Katalog.Where(t => t.IsyeriBazinda && t.Yururlukte(donem)))
        {
            try
            {
                sonuc.Add(t.Yontem switch
                {
                    HesapYontemi.GunlukSabitTutar => AsgariUcretDestegi(t, donem, isyeri, girdiler),
                    HesapYontemi.IssizlikIndirimi => Ek4(t, donem, isyeri, girdiler),
                    _ => new IsyeriDestegi(t.Kod, t.Ad, SonucDurumu.KontrolBekliyor, 0m, 0, ["Kontrol bekliyor: Formül doğrulanmadı, hesaplanmadı"]),
                });
            }
            catch (ParametreEksikException e)
            {
                sonuc.Add(new IsyeriDestegi(t.Kod, t.Ad, SonucDurumu.KontrolBekliyor, 0m, 0, ["Kontrol bekliyor: " + e.Message]));
            }
        }

        return sonuc;
    }

    private IsyeriDestegi AsgariUcretDestegi(TesvikTanimi t, Donem donem, IsyeriBilgisi i, IReadOnlyList<PersonelDonemGirdisi> girdiler)
    {
        var p = hesaplayici.Parametreler;
        var gunluk = p.Gerekli(ParametreAnahtari.AsgariUcretDestegiGunluk, donem.Ilk).Deger;
        var esikAnahtar = i.LinyitTaskomuru == true ? ParametreAnahtari.AsgariUcretDestegiEsikMaden
            : i.TopluIsSozlesmesi == true ? ParametreAnahtari.AsgariUcretDestegiEsikTis
            : ParametreAnahtari.AsgariUcretDestegiEsik;
        var esik = p.Gerekli(esikAnahtar, donem.Ilk).Deger;
        var gerekce = new List<string>();
        var eksik = false;
        var engel = false;
        if (i.Kamu is null || i.KayitDisiTespit is null || i.Borc == BorcDurumu.Bilinmiyor)
        {
            eksik = true;
            gerekce.Add("Kontrol bekliyor: Kamu, kayıt dışı tespiti veya borç bilgisi girilmemiş");
        }

        if (i.Kamu == true || i.KayitDisiTespit == true || i.Borc is BorcDurumu.Var or BorcDurumu.AsgariUcretAltinda)
        {
            engel = true;
            gerekce.Add("Uygun değil: Kamu işyeri, kayıt dışı tespiti veya yapılandırılmamış borç");
        }

        if (i.TopluIsSozlesmesi is null || i.LinyitTaskomuru is null)
        {
            eksik = true;
            gerekce.Add("Kontrol bekliyor: Toplu iş sözleşmesi / linyit-taşkömürü bilgisi girilmemiş (ücret eşiği buna bağlı)");
        }

        var yeniIsyeri = i.IlkTescilTarihi is { } tescil && tescil.Year == donem.Yil;
        var gun = 0;
        var kisi = 0;
        var bilinmeyen = 0;
        foreach (var g in girdiler.Where(g => g.Hizmet.PrimGunu > 0))
        {
            if (yeniIsyeri || g.Personel.OncekiYilEnDusukGunlukPek < esik)
            {
                gun += g.Hizmet.PrimGunu;
                kisi++;
            }
            else if (g.Personel.OncekiYilEnDusukGunlukPek is null)
            {
                bilinmeyen++;
            }
        }

        if (bilinmeyen > 0)
        {
            eksik = true;
            gerekce.Add($"Kontrol bekliyor: {bilinmeyen} personelin önceki yıl PEK bilgisi yok (önceki yılın APHB'si yüklenmemiş); bunlar tutara dahil edilmedi");
        }
        else if (kisi == 0 && !engel)
        {
            engel = true;
            gerekce.Add("Uygun değil: Önceki yıl günlük PEK'i eşiğin altında kalan personel yok");
        }

        gerekce.Add(string.Create(Tr, $"{kisi} personel, {gun} gün × {gunluk:N2} TL; eşik: önceki yıl günlük PEK {esik:N2} TL altı") + (yeniIsyeri ? " (yeni tescilli işyeri: eşik yok)" : string.Empty));
        gerekce.Add("Not: Yıl içinde bildirilen en az sigortalı sayısının altına düşülen aylarda destek verilmez (kontrol edilmedi)");
        var durum = engel ? SonucDurumu.UygunDegil : eksik ? SonucDurumu.KontrolBekliyor : SonucDurumu.Uygun;
        return new IsyeriDestegi(t.Kod, t.Ad, durum, TesvikHesaplayici.Yuvarla(gun * gunluk), kisi, gerekce);
    }

    private IsyeriDestegi Ek4(TesvikTanimi t, Donem donem, IsyeriBilgisi i, IReadOnlyList<PersonelDonemGirdisi> girdiler)
    {
        var d = Ek4Degerlendirme.Degerlendir(hesaplayici.Parametreler, donem, i);
        var pek = girdiler.Sum(g => g.Hizmet.Pek);
        var puan = hesaplayici.Parametreler.Gerekli(ParametreAnahtari.Ek4IssizlikIndirimi, donem.Ilk).Deger;
        var tutar = d.Durum == SonucDurumu.UygunDegil ? 0m : TesvikHesaplayici.Yuvarla(pek * puan);
        return new IsyeriDestegi(t.Kod, t.Ad, d.Durum, tutar, girdiler.Count, [.. d.Gerekceler, string.Create(Tr, $"%{puan * 100m:0.##} × toplam PEK {pek:N2}")]);
    }
}

/// <summary>4447 Ek 4 (çok tehlikeli işyerlerinde işsizlik sigortası işveren payı teşviki) uygunluk değerlendirmesi.</summary>
public static class Ek4Degerlendirme
{
    public sealed record Sonuc(SonucDurumu Durum, IReadOnlyList<string> Gerekceler, int AsgariCalisan, int SureYil);

    public static Sonuc Degerlendir(ParametreTablosu p, Donem donem, IsyeriBilgisi i)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(i);
        var asgari = (int)p.Gerekli(ParametreAnahtari.Ek4AsgariCalisan, donem.Ilk).Deger;
        var sure = (int)p.Gerekli(ParametreAnahtari.Ek4SureYil, donem.Ilk).Deger;
        var engel = new List<string>();
        var eksik = new List<string>();
        if (i.Tehlike is null)
        {
            eksik.Add("Tehlike sınıfı girilmemiş");
        }
        else if (i.Tehlike != TehlikeSinifi.CokTehlikeli)
        {
            engel.Add("İşyeri çok tehlikeli sınıfta değil");
        }

        if (i.IsverenCokTehlikeliCalisan is null)
        {
            eksik.Add("İşverenin çok tehlikeli işyerlerindeki çalışan sayısı hesaplanamadı");
        }
        else if (i.IsverenCokTehlikeliCalisan <= asgari)
        {
            engel.Add($"İşverenin çok tehlikeli işyerlerinde {asgari}'dan fazla çalışanı yok ({i.IsverenCokTehlikeliCalisan})");
        }

        if (i.AgirIsKazasiSon3Yil is null)
        {
            eksik.Add("Son 3 yıldaki ölümlü / sürekli iş göremezlikli iş kazası bilgisi girilmemiş");
        }
        else if (i.AgirIsKazasiSon3Yil == true)
        {
            engel.Add("Son 3 yılda ölümlü veya sürekli iş göremezlikle sonuçlanan iş kazası var");
        }

        if (i.IsgKatipSozlesmesi is null)
        {
            eksik.Add("İSG-KATİP sözleşme bilgisi girilmemiş");
        }
        else if (i.IsgKatipSozlesmesi == false)
        {
            engel.Add("İSG-KATİP'te onaylı ve devam eden İSG hizmet sözleşmesi yok");
        }

        var gerekce = new List<string>();
        gerekce.AddRange(engel.Select(e => "Uygun değil: " + e));
        gerekce.AddRange(eksik.Select(e => "Kontrol bekliyor: " + e));
        if (engel.Count == 0)
        {
            if (i.Ek4Baslangic is not { } basla)
            {
                eksik.Add("Teşvikin başladığı tarih girilmemiş (şartlar bu yıl sağlanıyorsa teşvik izleyen yılın 1 Ocak'ından başlar)");
                gerekce.Add("Kontrol bekliyor: " + eksik[^1]);
            }
            else if (donem.Ilk < basla)
            {
                engel.Add($"Teşvik {basla:dd.MM.yyyy} tarihinde başlıyor");
                gerekce.Add("Uygun değil: " + engel[^1]);
            }
            else if (donem.Ilk >= basla.AddYears(sure))
            {
                engel.Add($"{sure} yıllık süre {basla.AddYears(sure).AddDays(-1):dd.MM.yyyy} tarihinde doldu");
                gerekce.Add("Uygun değil: " + engel[^1]);
            }
            else
            {
                gerekce.Add($"Teşvik dönemi: {basla:dd.MM.yyyy} – {basla.AddYears(sure).AddDays(-1):dd.MM.yyyy}");
            }
        }

        gerekce.Add($"Şartlar her yıl yeniden sağlanmalı; teşvik şartların sağlandığı yılı izleyen takvim yılından itibaren {sure} yıl uygulanır");
        var durum = engel.Count > 0 ? SonucDurumu.UygunDegil : eksik.Count > 0 ? SonucDurumu.KontrolBekliyor : SonucDurumu.Uygun;
        return new Sonuc(durum, gerekce, asgari, sure);
    }
}
