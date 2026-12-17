using System.Globalization;
using Doruk.Application.Denetim;
using Doruk.Application.Kullanicilar;
using Doruk.Application.Ortak;
using Doruk.Domain.Kullanicilar;
using Doruk.Domain.Ortak;
using Doruk.Domain.Tesvik;
using Doruk.RuleEngine.Tesvik;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Tesvik;

public sealed record Ek4AySatiri(int Ay, int? Calisan, bool? SartSaglandi);

public sealed record Ek4IsyeriSonucu(
    Guid IsyeriId,
    string Unvan,
    string SicilNo,
    bool AltIsveren,
    string Durum,
    IReadOnlyList<string> Gerekceler,
    int AgirKazaSayisi,
    decimal YilPek,
    decimal TahminiYillikKazanc,
    DateOnly OnerilenBaslangic,
    DateOnly OnerilenBitis,
    DateOnly? KayitliBaslangic);

public sealed record Ek4SirketSonucu(
    Guid SirketId,
    string SirketUnvan,
    int CokTehlikeliIsyeri,
    int TehlikesiBilinmeyenIsyeri,
    string AylikSart,
    IReadOnlyList<Ek4AySatiri> Aylar,
    IReadOnlyList<Ek4IsyeriSonucu> Isyerleri);

public sealed record Ek4Raporu(
    int Yil,
    int AsgariCalisan,
    int SureYil,
    decimal IndirimPuani,
    string Dogrulama,
    IReadOnlyList<string> Notlar,
    IReadOnlyList<Ek4SirketSonucu> Sirketler);

/// <summary>
/// 4447 s.K. Ek Madde 4 bağımsız yıllık değerlendirmesi: <c>Y</c> yılında şartları sağlayan çok tehlikeli işyerleri
/// için teşvik <c>Y+1</c> yılının 1 Ocak'ından itibaren parametre tablosundaki süre (3 yıl) boyunca uygulanır.
/// Şartlar: işverenin çok tehlikeli işyerlerinde HER AY toplam asgari sayıdan (10) fazla çalışan; son 3 yılda ölümlü
/// veya sürekli iş göremezlikle sonuçlanan iş kazası olmaması; İSG-KATİP'te onaylı, devam eden sözleşme.
/// Çalışan sayıları yüklenmiş hizmet listesinden, ağır kazalar iş kazası kayıtlarından ve işyeri profilinden alınır.
/// SGK'ya bağlanmaz; sonuç SGK'nın teşvik tanımlamasıyla doğrulanmalıdır.
/// </summary>
public sealed class Ek4Service(
    IDorukDbContext db,
    IsyeriYetkiService yetki,
    MevzuatService mevzuat,
    DenetimKaydedici denetim,
    TimeProvider saat)
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly string[] AgirSonuclar = ["Olum", "SurekliIsGoremezlik"];

    public async Task<Ek4Raporu> DegerlendirAsync(int yil, Guid? sirketId, CancellationToken ct)
    {
        if (yil is < 2018 or > 2100)
        {
            throw new DomainException("Yıl 2018 veya sonrası olmalıdır (Ek 4 teşviki 2019'dan itibaren uygulanır).");
        }

        var paket = await mevzuat.PaketAsync(ct).ConfigureAwait(false);
        var referans = new DateOnly(yil + 1, 1, 1);
        var asgari = (int)paket.Parametreler.Gerekli(ParametreAnahtari.Ek4AsgariCalisan, referans).Deger;
        var sure = (int)paket.Parametreler.Gerekli(ParametreAnahtari.Ek4SureYil, referans).Deger;
        var puanDegeri = paket.Parametreler.Gerekli(ParametreAnahtari.Ek4IssizlikIndirimi, referans);
        var puan = puanDegeri.Deger;

        var isyerleri = await (from w in db.Workplaces.AsNoTracking()
                               join c in db.Companies.AsNoTracking() on w.CompanyId equals c.Id
                               where w.Aktif && (sirketId == null || w.CompanyId == sirketId)
                               select new { w.Id, w.CompanyId, Sirket = c.Unvan, w.Unvan, w.SicilNo, w.AltIsverenMi }).ToListAsync(ct).ConfigureAwait(false);
        var ids = isyerleri.Select(w => w.Id).ToList();
        var profiller = await db.IsyeriTesvikProfilleri.AsNoTracking().Where(p => ids.Contains(p.IsyeriId))
            .ToDictionaryAsync(p => p.IsyeriId, ct).ConfigureAwait(false);

        var ilk = (yil * 100) + 1;
        var son = (yil * 100) + 12;
        var aylik = (await db.HizmetKayitlari.AsNoTracking()
                .Where(h => ids.Contains(h.IsyeriId) && h.Donem >= ilk && h.Donem <= son)
                .GroupBy(h => new { h.IsyeriId, h.Donem })
                .Select(g => new
                {
                    g.Key.IsyeriId,
                    g.Key.Donem,
                    Calisan = g.Where(x => x.PrimGunu > 0).Select(x => x.PersonelId).Distinct().Count(),
                    Pek = g.Sum(x => x.Pek),
                })
                .ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(x => (x.IsyeriId, x.Donem));

        // "3 yıl içinde": değerlendirme yılı ve önceki iki takvim yılı (Y-2 … Y). Pencerenin tam sınırı DOĞRULANMADI.
        var kazaBas = new DateTimeOffset(yil - 2, 1, 1, 0, 0, 0, TimeSpan.FromHours(3)).ToUniversalTime();
        var kazaSon = new DateTimeOffset(yil + 1, 1, 1, 0, 0, 0, TimeSpan.FromHours(3)).ToUniversalTime();
        var agirKazalar = (await db.IsKazalari.AsNoTracking()
                .Where(k => ids.Contains(k.IsyeriId) && AgirSonuclar.Contains(k.Sonuc) && k.KazaZamani >= kazaBas && k.KazaZamani < kazaSon)
                .GroupBy(k => k.IsyeriId).Select(g => new { g.Key, Sayi = g.Count() })
                .ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(x => x.Key, x => x.Sayi);

        var sirketler = new List<Ek4SirketSonucu>();
        foreach (var s in isyerleri.GroupBy(w => new { w.CompanyId, w.Sirket }).OrderBy(g => g.Key.Sirket, StringComparer.Create(Tr, true)))
        {
            var cok = s.Where(w => profiller.TryGetValue(w.Id, out var p) && p.TehlikeSinifi == nameof(TehlikeSinifi.CokTehlikeli)).ToList();
            var bilinmeyen = s.Count(w => !profiller.TryGetValue(w.Id, out var p) || p.TehlikeSinifi is null);
            if (cok.Count == 0)
            {
                continue;
            }

            var aylar = new List<Ek4AySatiri>(12);
            for (var ay = 1; ay <= 12; ay++)
            {
                var donem = (yil * 100) + ay;
                var veriVar = cok.Any(w => aylik.ContainsKey((w.Id, donem)));
                if (!veriVar)
                {
                    aylar.Add(new Ek4AySatiri(ay, null, null));
                    continue;
                }

                var toplam = cok.Sum(w => aylik.TryGetValue((w.Id, donem), out var a) ? a.Calisan : 0);
                aylar.Add(new Ek4AySatiri(ay, toplam, toplam > asgari));
            }

            var aylikSart = aylar.Any(a => a.SartSaglandi == false) ? SonucDurumu.UygunDegil.ToString()
                : aylar.Any(a => a.SartSaglandi is null) ? SonucDurumu.KontrolBekliyor.ToString()
                : SonucDurumu.Uygun.ToString();

            var sonuclar = new List<Ek4IsyeriSonucu>(cok.Count);
            foreach (var w in cok.OrderBy(w => w.SicilNo, StringComparer.Ordinal))
            {
                var p = profiller[w.Id];
                var engel = new List<string>();
                var eksik = new List<string>();
                var bilgi = new List<string>();
                var eksikAylar = aylar.Where(a => a.SartSaglandi is null).Select(a => a.Ay).ToList();
                var tutmayanAylar = aylar.Where(a => a.SartSaglandi == false).ToList();
                if (tutmayanAylar.Count > 0)
                {
                    engel.Add($"Şirketin çok tehlikeli işyerlerinde şu aylarda {asgari}'dan fazla çalışan yok: "
                        + string.Join(", ", tutmayanAylar.Select(a => string.Create(Tr, $"{AyAdi(a.Ay)} ({a.Calisan})"))));
                }

                if (eksikAylar.Count > 0)
                {
                    eksik.Add("Şu aylar için hizmet listesi yüklenmemiş: " + string.Join(", ", eksikAylar.Select(AyAdi)));
                }

                var kaza = agirKazalar.GetValueOrDefault(w.Id);
                if (kaza > 0)
                {
                    engel.Add($"{yil - 2}–{yil} arasında {kaza} ölümlü / sürekli iş göremezlikli iş kazası kaydı var");
                }
                else if (p.AgirIsKazasiSon3Yil == true)
                {
                    engel.Add("İşyeri profilinde son 3 yılda ağır iş kazası olduğu belirtilmiş");
                }
                else if (p.AgirIsKazasiSon3Yil is null)
                {
                    eksik.Add("Kayıtlı ağır kaza yok, ancak işyeri profilinde 'son 3 yılda ağır iş kazası' bilgisi onaylanmamış");
                }

                if (p.IsgKatipSozlesmesi is null)
                {
                    eksik.Add("İSG-KATİP sözleşme bilgisi girilmemiş");
                }
                else if (p.IsgKatipSozlesmesi == false)
                {
                    engel.Add("İSG-KATİP'te onaylı ve devam eden İSG hizmet sözleşmesi yok");
                }

                var yilPek = Enumerable.Range(1, 12).Sum(ay => aylik.TryGetValue((w.Id, (yil * 100) + ay), out var a) ? a.Pek : 0m);
                var basla = new DateOnly(yil + 1, 1, 1);
                var bitis = basla.AddYears(sure).AddDays(-1);
                bilgi.Add(string.Create(Tr, $"Teşvik dönemi (şartlar sağlanırsa): {basla:dd.MM.yyyy} – {bitis:dd.MM.yyyy}"));
                bilgi.Add(string.Create(Tr, $"Tahmini yıllık kazanç: %{puan * 100m:0.##} × {yil} yılı toplam PEK {yilPek:N2} TL (gelecek yılların PEK'i bilinmediğinden yaklaşık)"));
                if (p.Ek4Baslangic is { } kayitli && kayitli != basla)
                {
                    bilgi.Add(string.Create(Tr, $"İşyerinde kayıtlı başlangıç tarihi: {kayitli:dd.MM.yyyy}"));
                }

                var durum = engel.Count > 0 ? SonucDurumu.UygunDegil : eksik.Count > 0 ? SonucDurumu.KontrolBekliyor : SonucDurumu.Uygun;
                var gerekce = engel.Select(e => "Uygun değil: " + e).Concat(eksik.Select(e => "Kontrol bekliyor: " + e)).Concat(bilgi).ToList();
                sonuclar.Add(new Ek4IsyeriSonucu(w.Id, w.Unvan, w.SicilNo, w.AltIsverenMi, durum.ToString(), gerekce, kaza, yilPek,
                    durum == SonucDurumu.UygunDegil ? 0m : decimal.Round(yilPek * puan, 2), basla, bitis, p.Ek4Baslangic));
            }

            sirketler.Add(new Ek4SirketSonucu(s.Key.CompanyId, s.Key.Sirket, cok.Count, bilinmeyen, aylikSart, aylar, sonuclar));
        }

        var notlar = new List<string>
        {
            "Bu değerlendirme yüklenmiş hizmet listesi ve girilen bilgilerle yapılır; SGK sorgusu DEĞİLDİR. Teşvik SGK'da tanımlanmadan uygulanmaz.",
            "Çok tehlikeli sınıf, işyeri profilindeki tehlike sınıfından alınır (6331 s.K. sınıflandırması). Tehlike sınıfı girilmeyen işyerleri sayıma katılmaz.",
            string.Create(Tr, $"Çalışan sayısı: her ay prim günü olan farklı sigortalılar, şirketin çok tehlikeli işyerlerinde toplanır; şart her ay {asgari}'dan fazla olmasıdır."),
            "Ağır kaza penceresi değerlendirme yılı ile önceki iki takvim yılı olarak alınmıştır; tam sınır DOĞRULANMADI.",
        };
        denetim.Ekle(new DenetimOlayi("tesvik.ek4_degerlendir", "ek4") { Ayrinti = new { yil, sirketId, Sirket = sirketler.Count } });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return new Ek4Raporu(yil, asgari, sure, puan, puanDegeri.Dogrulama.ToString(), notlar, sirketler);
    }

    /// <summary>
    /// Uygun çıkan işyeri için teşvik başlangıcını (Y+1 yılının 1 Ocak'ı) işyeri profiline yazar. Bu yalnızca DORUK'taki
    /// bilgidir; SGK'da teşvik tanımlaması yapmaz.
    /// </summary>
    public async Task<DateOnly> BaslangicKaydetAsync(Guid isyeriId, int yil, CancellationToken ct)
    {
        await yetki.GerekliAsync(isyeriId, IsyeriIzni.Yazma, ct).ConfigureAwait(false);
        var w = await db.Workplaces.AsNoTracking().Where(x => x.Id == isyeriId).Select(x => new { x.CompanyId }).FirstOrDefaultAsync(ct).ConfigureAwait(false)
            ?? throw new NotFoundException("İşyeri bulunamadı.");
        var rapor = await DegerlendirAsync(yil, w.CompanyId, ct).ConfigureAwait(false);
        var sonuc = rapor.Sirketler.SelectMany(s => s.Isyerleri).FirstOrDefault(i => i.IsyeriId == isyeriId)
            ?? throw new DomainException("İşyeri çok tehlikeli sınıfta görünmüyor; önce işyeri profilinde tehlike sınıfını girin.");
        if (sonuc.Durum != nameof(SonucDurumu.Uygun))
        {
            throw new DomainException("Başlangıç tarihi yalnızca bütün şartları sağlayan (Uygun) işyerleri için kaydedilebilir.");
        }

        var p = await db.IsyeriTesvikProfilleri.FirstAsync(x => x.IsyeriId == isyeriId, ct).ConfigureAwait(false);
        p.Ek4Baslangic = sonuc.OnerilenBaslangic;
        p.GuncellemeZamani = saat.GetUtcNow();
        denetim.Ekle(new DenetimOlayi("tesvik.ek4_baslangic", "isyeri", isyeriId.ToString())
        {
            IsyeriId = isyeriId,
            Ayrinti = new { yil, Baslangic = sonuc.OnerilenBaslangic },
        });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return sonuc.OnerilenBaslangic;
    }

    /// <summary>Panel için: bugün Ek 4 dönemi içinde olan (başlangıcı kayıtlı) işyeri sayısı.</summary>
    public async Task<int> AktifIsyeriSayisiAsync(CancellationToken ct)
    {
        var bugun = DateOnly.FromDateTime(saat.GetUtcNow().UtcDateTime);
        var paket = await mevzuat.PaketAsync(ct).ConfigureAwait(false);
        var sure = (int)paket.Parametreler.Gerekli(ParametreAnahtari.Ek4SureYil, bugun).Deger;
        var enErken = bugun.AddYears(-sure).AddDays(1);
        return await (from p in db.IsyeriTesvikProfilleri.AsNoTracking()
                      join w in db.Workplaces.AsNoTracking() on p.IsyeriId equals w.Id
                      where w.Aktif && p.Ek4Baslangic != null && p.Ek4Baslangic <= bugun && p.Ek4Baslangic >= enErken
                      select p).CountAsync(ct).ConfigureAwait(false);
    }

    private static string AyAdi(int ay) => Tr.DateTimeFormat.GetAbbreviatedMonthName(ay);
}
