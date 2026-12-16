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

        return api;
    }
}

internal sealed record AnalizBaslat(string Donem);
