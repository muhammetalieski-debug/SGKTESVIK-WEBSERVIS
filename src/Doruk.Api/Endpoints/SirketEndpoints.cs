using Doruk.Api.Guvenlik;
using Doruk.Application.Kiracilar;
using Doruk.Application.Ortak;

namespace Doruk.Api.Endpoints;

internal static class SirketEndpoints
{
    public static RouteGroupBuilder MapSirketEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/sirketler").WithTags("Şirketler").RequireAuthorization(Politikalar.KiraciUyesi);

        g.MapGet("/", (SirketService s, int? sayfa, int? boyut, string? ara, CancellationToken ct) =>
            s.ListeleAsync(new SayfaIstegi(sayfa ?? 1, boyut ?? 50), ara, ct));

        g.MapGet("/{id:guid}", (Guid id, SirketService s, CancellationToken ct) => s.GetirAsync(id, ct))
            .WithName("SirketGetir");

        g.MapPost("/", async (SirketOlustur komut, SirketService s, CancellationToken ct) =>
            {
                var sirket = await s.OlusturAsync(komut, ct).ConfigureAwait(false);
                return TypedResults.CreatedAtRoute(sirket, "SirketGetir", new { id = sirket.Id });
            })
            .RequireAuthorization(Politikalar.KiraciYonetimi);

        g.MapPut("/{id:guid}", (Guid id, SirketGuncelle komut, SirketService s, CancellationToken ct) =>
                s.GuncelleAsync(id, komut, ct))
            .RequireAuthorization(Politikalar.KiraciYonetimi);

        return api;
    }
}
