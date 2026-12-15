using Doruk.Api.Guvenlik;
using Doruk.Application.IceAktarma;
using Doruk.Domain.Ortak;

namespace Doruk.Api.Endpoints;

internal static class IceAktarmaEndpoints
{
    public const long AzamiDosyaBoyutu = 5 * 1024 * 1024;

    public static RouteGroupBuilder MapIceAktarmaEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/ice-aktarma/isyerleri")
            .WithTags("Toplu içe aktarma")
            .RequireAuthorization(Politikalar.KiraciYonetimi);

        g.MapGet("/sablon", () => Results.File(IsyeriIceAktarmaService.Sablon(), "text/csv; charset=utf-8", "isyeri-ice-aktarma-sablonu.csv"))
            .WithSummary("Excel'de açılabilen boş CSV şablonu. Sicil no sütununu Excel'de 'Metin' biçiminde tutun.");

        // Dosya alanı 'dosya'. CSRF koruması özel başlıkla yapıldığından ASP.NET antiforgery kullanılmaz.
        g.MapPost("/", async (HttpRequest istek, bool? kaydet, IsyeriIceAktarmaService s, CancellationToken ct) =>
            {
                if (!istek.HasFormContentType)
                {
                    throw new DomainException("Dosya 'multipart/form-data' ile 'dosya' alanında gönderilmelidir.");
                }

                var form = await istek.ReadFormAsync(ct).ConfigureAwait(false);
                var dosya = form.Files.GetFile("dosya") ?? throw new DomainException("'dosya' alanında dosya yok.");
                if (dosya.Length is 0 or > AzamiDosyaBoyutu)
                {
                    throw new DomainException("Dosya boş olamaz ve en fazla 5 MB olabilir.");
                }

                await using var akis = dosya.OpenReadStream();
                using var bellek = new MemoryStream();
                await akis.CopyToAsync(bellek, ct).ConfigureAwait(false);
                bellek.Position = 0;
                return await s.IceAktarAsync(bellek, dosya.FileName, kaydet ?? false, ct).ConfigureAwait(false);
            })
            .DisableAntiforgery()
            .WithSummary("İşyerlerini ve SGK giriş bilgilerini Excel/CSV'den alır. kaydet=false (varsayılan) yalnızca önizler; "
                + "kaydet=true hiçbir satırda hata yoksa tek işlemde kaydeder. Şifreler yanıtta hiç dönmez. Yalnızca kiracı yöneticisi.");

        return api;
    }
}
