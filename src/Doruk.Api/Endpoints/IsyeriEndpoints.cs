using Doruk.Api.Guvenlik;
using Doruk.Application.Isyerleri;
using Doruk.Application.Ortak;

namespace Doruk.Api.Endpoints;

internal static class IsyeriEndpoints
{
    public static RouteGroupBuilder MapIsyeriEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/isyerleri").WithTags("İşyerleri").RequireAuthorization(Politikalar.KiraciUyesi);

        g.MapGet("/", (IsyeriService s, int? sayfa, int? boyut, Guid? sirketId, string? ara, CancellationToken ct) =>
            s.ListeleAsync(new SayfaIstegi(sayfa ?? 1, boyut ?? 50), sirketId, ara, ct));

        g.MapGet("/{id:guid}", (Guid id, IsyeriService s, CancellationToken ct) => s.GetirAsync(id, ct))
            .WithName("IsyeriGetir");

        g.MapPost("/", async (IsyeriOlustur komut, IsyeriService s, CancellationToken ct) =>
            {
                var w = await s.OlusturAsync(komut, ct).ConfigureAwait(false);
                return TypedResults.CreatedAtRoute(w, "IsyeriGetir", new { id = w.Id });
            })
            .RequireAuthorization(Politikalar.KiraciYonetimi);

        g.MapPut("/{id:guid}", (Guid id, IsyeriGuncelle komut, IsyeriService s, CancellationToken ct) =>
                s.GuncelleAsync(id, komut, ct))
            .RequireAuthorization(Politikalar.KiraciYonetimi);

        g.MapPost("/sicil-no-cozumle", (SicilCozumleIstegi istek) => IsyeriService.Cozumle(istek.SicilNo))
            .WithSummary("Sicil numarasını kaydetmeden doğrular ve bileşenlerine ayırır. Kontrol haneleri denetlenmez (DOĞRULANMADI).");

        return api;
    }
}

internal sealed record SicilCozumleIstegi(string SicilNo);
