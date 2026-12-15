using Doruk.Api.Guvenlik;
using Doruk.Application.Kiracilar;
using Doruk.Application.Ortak;

namespace Doruk.Api.Endpoints;

internal static class KiraciEndpoints
{
    public static RouteGroupBuilder MapKiraciEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/kiracilar").WithTags("Kiracılar").RequireAuthorization(Politikalar.Kullanici);

        g.MapGet("/", (KiraciService s, int? sayfa, int? boyut, CancellationToken ct) =>
                s.ListeleAsync(new SayfaIstegi(sayfa ?? 1, boyut ?? 50), ct))
            .WithSummary("Kiracıları listeler. Süper yönetici hepsini, diğer kullanıcılar yalnızca kendi kiracısını görür.");

        g.MapGet("/{id:guid}", (Guid id, KiraciService s, CancellationToken ct) => s.GetirAsync(id, ct))
            .WithName("KiraciGetir");

        g.MapPost("/", async (KiraciOlustur komut, KiraciService s, CancellationToken ct) =>
            {
                var k = await s.OlusturAsync(komut, ct).ConfigureAwait(false);
                return TypedResults.CreatedAtRoute(k, "KiraciGetir", new { id = k.Id });
            })
            .RequireAuthorization(Politikalar.SuperYonetici);

        g.MapPut("/{id:guid}", (Guid id, KiraciGuncelle komut, KiraciService s, CancellationToken ct) =>
                s.GuncelleAsync(id, komut, ct))
            .RequireAuthorization(Politikalar.SuperYonetici);

        return api;
    }
}
