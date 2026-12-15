using Doruk.Api.Guvenlik;
using Doruk.Application.Isyerleri;
using Doruk.Domain.Isyerleri;
using Doruk.Infrastructure.Kasa;

namespace Doruk.Api.Endpoints;

internal static class SgkKimlikEndpoints
{
    public static RouteGroupBuilder MapSgkKimlikEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/isyerleri/{id:guid}/sgk-kimlik")
            .WithTags("SGK kimlik bilgileri")
            .RequireAuthorization(Politikalar.KiraciUyesi);

        g.MapGet("/", (Guid id, SgkKimlikService s, CancellationToken ct) => s.DurumAsync(id, ct))
            .WithSummary("Hangi alanların tanımlı olduğunu döner. Şifreler ve kullanıcı adı asla dönmez. SORGU yetkisi gerekir.");

        g.MapPut("/", (Guid id, SgkKimlikGuncelle istek, SgkKimlikService s, CancellationToken ct) => s.YazAsync(id, istek, ct))
            .WithSummary("Girilen alanları şifreleyip kaydeder; boş bırakılan alan değişmez. ONAY yetkisi veya kiracı yöneticisi gerekir.");

        g.MapDelete("/{alan}", (Guid id, SgkKimlikAlani alan, SgkKimlikService s, CancellationToken ct) => s.SilAsync(id, alan, ct))
            .WithSummary("Bir alanı siler. ONAY yetkisi veya kiracı yöneticisi gerekir.");

        return api;
    }

    public static RouteGroupBuilder MapKasaEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/yonetim/kasa/anahtar-yenile", (AnahtarYenilemeService s, CancellationToken ct) => s.YenileAsync(ct))
            .WithTags("Yönetim")
            .WithSummary("Tüm firma ve sistem veri anahtarlarını yeniler, kayıtları yeniden şifreler. Yalnızca süper yönetici.")
            .RequireAuthorization(Politikalar.SuperYonetici);
        return api;
    }
}
