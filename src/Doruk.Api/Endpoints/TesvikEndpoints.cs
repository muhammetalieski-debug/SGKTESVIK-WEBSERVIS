using Doruk.Api.Guvenlik;
using Doruk.Application.Tesvik;
using Doruk.Domain.Ortak;

namespace Doruk.Api.Endpoints;

internal static class TesvikEndpoints
{
    /// <summary>Kestrel ve IIS'in varsayılan istek sınırı (30 MB) içinde kalır.</summary>
    public const long AzamiAphbBoyutu = 28 * 1024 * 1024;

    public static RouteGroupBuilder MapTesvikEndpoints(this RouteGroupBuilder api)
    {
        var mevzuat = api.MapGroup("/mevzuat").WithTags("Mevzuat").RequireAuthorization(Politikalar.Kullanici);
        mevzuat.MapGet("/tesvikler", (MevzuatService s, CancellationToken ct) => s.KatalogAsync(ct))
            .WithSummary("Teşvik kataloğu: yasal dayanak, tarihler, doğrulama durumu ve resmî kaynak bağlantısı. Kaldırılan teşvikler 'yururlukte=false'.");
        mevzuat.MapGet("/parametreler", (MevzuatService s, CancellationToken ct) => s.ParametrelerAsync(ct))
            .WithSummary("Tarih bazlı mevzuat parametre tablosu (oranlar, tutarlar, süreler).");
        mevzuat.MapPost("/parametreler", (ParametreEkle e, MevzuatService s, CancellationToken ct) => s.EkleAsync(e, ct))
            .RequireAuthorization(Politikalar.SuperYonetici)
            .WithSummary("Yeni dönem parametre değeri ekler; açık kalan önceki değer bir gün öncesinde kapatılır. Yalnızca süper yönetici.");

        var g = api.MapGroup("/tesvik").WithTags("Teşvik").RequireAuthorization(Politikalar.KiraciUyesi);

        g.MapGet("/aphb/sablon", () => Results.File(AphbIceAktarmaService.Sablon(), "text/csv; charset=utf-8", "aphb-ice-aktarma-sablonu.csv"))
            .WithSummary("APHB / hizmet listesi içe aktarma şablonu (CSV, Excel'de açılır).");

        g.MapPost("/aphb", async (HttpRequest istek, Guid? isyeriId, bool? kaydet, AphbIceAktarmaService s, CancellationToken ct) =>
            {
                if (!istek.HasFormContentType)
                {
                    throw new DomainException("Dosya 'multipart/form-data' ile 'dosya' alanında gönderilmelidir.");
                }

                var form = await istek.ReadFormAsync(ct).ConfigureAwait(false);
                var dosya = form.Files.GetFile("dosya") ?? throw new DomainException("'dosya' alanında dosya yok.");
                if (dosya.Length is 0 or > AzamiAphbBoyutu)
                {
                    throw new DomainException("Dosya boş olamaz ve en fazla 28 MB olabilir.");
                }

                await using var akis = dosya.OpenReadStream();
                using var bellek = new MemoryStream();
                await akis.CopyToAsync(bellek, ct).ConfigureAwait(false);
                bellek.Position = 0;
                return await s.IceAktarAsync(bellek, dosya.FileName, isyeriId, kaydet ?? false, ct).ConfigureAwait(false);
            })
            .DisableAntiforgery()
            .WithSummary("APHB / hizmet listesi satırlarını Excel/CSV'den alır (kullanıcının SGK'dan indirdiği veya bordrodan ürettiği dosya). "
                + "kaydet=false önizler; kaydet=true hiçbir satırda hata yoksa kaydeder. İşyerinde YAZMA yetkisi ister. TC ve ad soyad şifreli saklanır.");

        g.MapGet("/hizmet-listesi.xlsx", async (string baslangic, string bitis, Guid? sirketId, Guid? isyeriId, bool? altIsverenDahil,
                HizmetListesiAktarmaService s, CancellationToken ct) =>
            {
                var f = new HizmetAktarmaFiltresi(baslangic, bitis, sirketId, isyeriId, altIsverenDahil ?? true);
                var (ilk, son) = HizmetListesiAktarmaService.Aralik(f);
                // Büyük dosyalar bellekte tutulmaz: geçici dosyaya yazılır, gönderildikten sonra silinir.
                var yol = Path.Combine(Path.GetTempPath(), $"doruk-hizmet-{Guid.NewGuid():N}.xlsx");
                var dosya = new FileStream(yol, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
                try
                {
                    await s.XlsxAsync(f, dosya, ct).ConfigureAwait(false);
                    dosya.Position = 0;
                    return Results.File(dosya, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        $"hizmet-listesi-{ilk.Yil:0000}-{ilk.Ay:00}_{son.Yil:0000}-{son.Ay:00}.xlsx");
                }
                catch
                {
                    await dosya.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            })
            .WithSummary("Yüklenmiş hizmet listelerini dönem aralığıyla (ör. 2017/01–2026/11), alt işverenler dahil Excel'e aktarır: "
                + "Bilgi, Özet (işyeri × dönem) ve Hizmet listesi sayfaları. SGK'ya bağlanmaz. Kişisel veri içerir; indirme denetim kaydına yazılır.");

        g.MapGet("/isyerleri/{id:guid}/profil", (Guid id, IsyeriProfilService s, CancellationToken ct) => s.GetirAsync(id, ct))
            .WithSummary("İşyerinin teşvik şartlarını etkileyen bilgileri (imalat, kamu, borç, tehlike sınıfı …). Boş alan 'bilinmiyor'.");
        g.MapPut("/isyerleri/{id:guid}/profil", (Guid id, IsyeriProfilGuncelle p, IsyeriProfilService s, CancellationToken ct) => s.GuncelleAsync(id, p, ct))
            .WithSummary("İşyeri teşvik profilini günceller (YAZMA yetkisi).");
        g.MapGet("/personeller/{id:guid}", (Guid id, IsyeriProfilService s, CancellationToken ct) => s.PersonelGetirAsync(id, ct))
            .WithSummary("Personelin teşvik bilgileri (boş alan 'bilinmiyor').");
        g.MapPut("/personeller/{id:guid}", async (Guid id, PersonelBilgiGuncelle p, IsyeriProfilService s, CancellationToken ct) =>
            {
                await s.PersonelGuncelleAsync(id, p, ct).ConfigureAwait(false);
                return Results.NoContent();
            })
            .WithSummary("Personelin teşvik bilgilerini günceller (YAZMA yetkisi).");

        g.MapPost("/analizler", (AnalizBaslat a, TesvikAnalizService s, CancellationToken ct) => s.CalistirAsync(a.Donem, ct))
            .WithSummary("Dönem için en avantajlı teşvik analizini çalıştırır (yüklenmiş APHB verisinden; SGK'ya bağlanmaz).");
        g.MapGet("/analizler", (TesvikAnalizService s, CancellationToken ct) => s.GecmisAsync(ct))
            .WithSummary("Son 24 analiz.");
        g.MapGet("/analizler/son", async (TesvikAnalizService s, CancellationToken ct) =>
                await s.SonAsync(ct).ConfigureAwait(false) is { } o ? Results.Ok(o) : Results.NoContent())
            .WithSummary("En son analizin özeti.");
        g.MapGet("/analizler/isyerleri", (Guid? analizId, TesvikAnalizService s, CancellationToken ct) => s.IsyerleriAsync(analizId, ct))
            .WithSummary("Analizin işyeri toplamları ve işyeri bazındaki destekler (asgari ücret desteği, 4447 Ek 4).");
        g.MapGet("/rapor", (Guid? analizId, Guid? isyeriId, string? durum, bool? sadeceKazanc, int? sayfa, int? boyut, TesvikAnalizService s, CancellationToken ct) =>
                s.RaporAsync(new RaporFiltresi(analizId, isyeriId, durum, sadeceKazanc ?? false, sayfa ?? 1, boyut ?? 100), ct))
            .WithSummary("En avantajlı teşvik raporu (personel bazında). Durum: Uygun, KontrolBekliyor, UygunDegil.");
        g.MapGet("/rapor.csv", async (Guid? analizId, Guid? isyeriId, string? durum, bool? sadeceKazanc, TesvikAnalizService s, CancellationToken ct) =>
                Results.File(await s.CsvAsync(new RaporFiltresi(analizId, isyeriId, durum, sadeceKazanc ?? false), ct).ConfigureAwait(false),
                    "text/csv; charset=utf-8", "tesvik-raporu.csv"))
            .WithSummary("Raporun tamamı CSV olarak (kişisel veri içerir; indirme denetim kaydına yazılır).");
        g.MapGet("/satirlar/{id:guid}/secenekler", async (Guid id, TesvikAnalizService s, CancellationToken ct) =>
                Results.Text(await s.SeceneklerAsync(id, ct).ConfigureAwait(false), "application/json"))
            .WithSummary("Bir personel için bütün teşvik seçeneklerinin hesap ayrıntısı.");

        // Panel: borç, iş kazası bildirim süresi ve Ek 4 göstergeleri.
        g.MapGet("/uyum-ozeti", async (BorcService borc, IsKazasiService kaza, Ek4Service ek4, CancellationToken ct) =>
            {
                var b = await borc.OzetAsync(ct).ConfigureAwait(false);
                var (geciken, bekleyen) = await kaza.BekleyenSayisiAsync(ct).ConfigureAwait(false);
                var aktif = await ek4.AktifIsyeriSayisiAsync(ct).ConfigureAwait(false);
                return new UyumOzeti(b.AcikToplam, b.VadesiGecen, b.AltIsverenAcik, b.AcikKayit, geciken, bekleyen, aktif);
            })
            .WithSummary("Panel göstergeleri: açık / vadesi geçen SGK borcu (elle girilen, SGK'dan doğrulanmadı), bildirim süresi geçen ve bekleyen iş kazaları, Ek 4 dönemindeki işyerleri.");

        var ek4 = g.MapGroup("/ek4");
        ek4.MapGet("", (int yil, Guid? sirketId, Ek4Service s, CancellationToken ct) => s.DegerlendirAsync(yil, sirketId, ct))
            .WithSummary("4447 Ek Madde 4 yıllık değerlendirmesi: yıl içindeki aylık çalışan şartı, ağır iş kazası, İSG-KATİP; teşvik izleyen yıldan itibaren 3 yıl. SGK'ya bağlanmaz.");
        ek4.MapPost("/isyerleri/{id:guid}/baslangic", async (Guid id, int yil, Ek4Service s, CancellationToken ct) =>
                new { Baslangic = await s.BaslangicKaydetAsync(id, yil, ct).ConfigureAwait(false) })
            .WithSummary("Uygun çıkan işyerinde Ek 4 başlangıç tarihini (yıl+1, 1 Ocak) işyeri profiline yazar. SGK'da tanımlama YAPMAZ. YAZMA yetkisi.");

        var borclar = g.MapGroup("/borclar");
        borclar.MapGet("", (Guid? isyeriId, bool? sadeceAcik, BorcService s, CancellationToken ct) => s.ListeleAsync(isyeriId, sadeceAcik ?? false, ct))
            .WithSummary("SGK borç kayıtları (elle / Excel ile girilir; SGK'dan canlı sorgu YOK, tutarlar doğrulanmadı).");
        borclar.MapGet("/ozet", (BorcService s, CancellationToken ct) => s.OzetAsync(ct))
            .WithSummary("Ana işveren (sicilin ilk 23 hanesi) ve alt işverenler bazında açık borç toplamları.");
        borclar.MapGet("/sablon", () => Results.File(BorcService.Sablon(), "text/csv; charset=utf-8", "sgk-borc-sablonu.csv"))
            .WithSummary("Borç içe aktarma şablonu (CSV, Excel'de açılır).");
        borclar.MapPost("", (BorcKaydet k, BorcService s, CancellationToken ct) => s.EkleAsync(k, ct)).WithSummary("Borç kaydı ekler (YAZMA yetkisi).");
        borclar.MapPut("/{id:guid}", (Guid id, BorcKaydet k, BorcService s, CancellationToken ct) => s.GuncelleAsync(id, k, ct))
            .WithSummary("Borç kaydını günceller (ödeme tarihi girilince kapanır).");
        borclar.MapDelete("/{id:guid}", async (Guid id, BorcService s, CancellationToken ct) =>
            {
                await s.SilAsync(id, ct).ConfigureAwait(false);
                return Results.NoContent();
            })
            .WithSummary("Borç kaydını siler.");
        borclar.MapPost("/ice-aktar", async (HttpRequest istek, bool? kaydet, BorcService s, CancellationToken ct) =>
            {
                if (!istek.HasFormContentType)
                {
                    throw new DomainException("Dosya 'multipart/form-data' ile 'dosya' alanında gönderilmelidir.");
                }

                var form = await istek.ReadFormAsync(ct).ConfigureAwait(false);
                var dosya = form.Files.GetFile("dosya") ?? throw new DomainException("'dosya' alanında dosya yok.");
                if (dosya.Length is 0 or > 10 * 1024 * 1024)
                {
                    throw new DomainException("Dosya boş olamaz ve en fazla 10 MB olabilir.");
                }

                await using var akis = dosya.OpenReadStream();
                using var bellek = new MemoryStream();
                await akis.CopyToAsync(bellek, ct).ConfigureAwait(false);
                bellek.Position = 0;
                return await s.IceAktarAsync(bellek, dosya.FileName, kaydet ?? false, ct).ConfigureAwait(false);
            })
            .DisableAntiforgery()
            .WithSummary("Borç satırlarını Excel/CSV'den alır. kaydet=false önizler; kaydet=true hiçbir satırda hata yoksa kaydeder.");

        var kazalar = g.MapGroup("/is-kazalari");
        kazalar.MapGet("", (Guid? isyeriId, bool? sadeceBekleyen, IsKazasiService s, CancellationToken ct) => s.ListeleAsync(isyeriId, sadeceBekleyen ?? false, ct))
            .WithSummary("İş kazaları ve SGK'ya bildirim süresi durumu (5510 m.13: kazadan sonraki 3 iş günü). DORUK bildirim göndermez.");
        kazalar.MapGet("/personeller", (Guid isyeriId, IsKazasiService s, CancellationToken ct) => s.PersonellerAsync(isyeriId, ct))
            .WithSummary("Kazazede seçimi için işyeri personeli (TC'nin yalnız son iki hanesi).");
        kazalar.MapPost("", (IsKazasiKaydet k, IsKazasiService s, CancellationToken ct) => s.EkleAsync(k, ct)).WithSummary("İş kazası kaydı ekler (YAZMA yetkisi).");
        kazalar.MapPut("/{id:guid}", (Guid id, IsKazasiKaydet k, IsKazasiService s, CancellationToken ct) => s.GuncelleAsync(id, k, ct))
            .WithSummary("İş kazası kaydını günceller (SGK bildirim tarihi ve numarası buraya girilir).");
        kazalar.MapDelete("/{id:guid}", async (Guid id, IsKazasiService s, CancellationToken ct) =>
            {
                await s.SilAsync(id, ct).ConfigureAwait(false);
                return Results.NoContent();
            })
            .WithSummary("İş kazası kaydını siler.");

        return api;
    }
}

internal sealed record AnalizBaslat(string Donem);

internal sealed record UyumOzeti(decimal BorcAcik, decimal BorcVadesiGecen, decimal BorcAltIsveren, int BorcKayit, int KazaGeciken, int KazaBekleyen, int Ek4Aktif);
