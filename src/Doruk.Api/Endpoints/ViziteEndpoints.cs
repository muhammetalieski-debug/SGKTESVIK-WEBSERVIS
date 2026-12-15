using Doruk.Api.Guvenlik;
using Doruk.Application.Ortak;
using Doruk.Application.Vizite;

namespace Doruk.Api.Endpoints;

internal static class ViziteEndpoints
{
    public static RouteGroupBuilder MapViziteEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/vizite")
            .WithTags("Vizite")
            .RequireAuthorization(Politikalar.KiraciUyesi);

        g.MapPost("/sorgular", async (ViziteSorguBaslat istek, ViziteSorguService s, CancellationToken ct) =>
                TypedResults.Accepted($"/api/v1/vizite/sorgular", await s.BaslatAsync(istek, ct).ConfigureAwait(false)))
            .WithSummary("Toplu Vizite rapor sorgusu başlatır (yalnızca okuma). isyeriIdleri boşsa SORGU yetkisi olan ve Vizite bilgileri tam tüm işyerleri. "
                + "Arka planda yürür; ilerleme için GET /vizite/sorgular/{id}.");

        g.MapGet("/sorgular/son", async (ViziteSorguService s, CancellationToken ct) =>
                await s.SonAsync(ct).ConfigureAwait(false) is { } d ? Results.Ok(d) : Results.NoContent())
            .WithSummary("En son toplu sorgu ve işyeri işyeri sonuçları.");

        g.MapGet("/sorgular/{id:guid}", (Guid id, ViziteSorguService s, CancellationToken ct) => s.GetirAsync(id, true, ct))
            .WithSummary("Toplu sorgunun ilerlemesi ve işyeri sonuçları.");

        g.MapGet("/raporlar", (ViziteSorguService s, Guid? isyeriId, int? vaka, DateOnly? kontrolBitis, string? ara, int? sayfa, int? boyut, CancellationToken ct) =>
                s.RaporlarAsync(new ViziteRaporSorgusu(isyeriId, vaka, kontrolBitis, ara), new SayfaIstegi(sayfa ?? 1, boyut ?? 50), ct))
            .WithSummary("Vizite'den okunan raporlar; işbaşı kontrol tarihi yakın olan önce. TC kimlik no maskeli döner.");

        return api;
    }
}
