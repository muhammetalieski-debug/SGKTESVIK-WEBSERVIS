using Doruk.Api.Guvenlik;
using Doruk.Application.Bildirimler;
using Doruk.Application.Ortak;
using Doruk.Application.Sgk;

namespace Doruk.Api.Endpoints;

internal static class SgkBaglantiEndpoints
{
    public static RouteGroupBuilder MapSgkBaglantiEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/isyerleri/{id:guid}/baglanti-testi")
            .WithTags("SGK bağlantı testi")
            .RequireAuthorization(Politikalar.KiraciUyesi);

        g.MapGet("/", (Guid id, BaglantiTestiService s, CancellationToken ct) => s.DurumlarAsync(id, ct))
            .WithSummary("Her SGK servisi için son bağlantı testinin sonucunu ve testin durdurulup durdurulmadığını döner. SORGU yetkisi gerekir.");

        g.MapPost("/", (Guid id, BaglantiTestiIstegi istek, BaglantiTestiService s, CancellationToken ct) => s.TestEtAsync(id, istek, ct))
            .WithSummary("Kasadaki bilgilerle SGK'ya yalnızca giriş dener, veri göndermez. SORGU yetkisi gerekir. Dakikada bir test (429); "
                + "arka arkaya iki hatalı şifreden sonra bilgiler güncellenene kadar durdurulur (409).");

        return api;
    }

    public static RouteGroupBuilder MapBildirimEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/bildirimler")
            .WithTags("Bildirimler")
            .RequireAuthorization(Politikalar.KiraciUyesi);

        g.MapGet("/", (BildirimService s, bool? okunmamis, int? sayfa, int? boyut, CancellationToken ct) =>
                s.ListeleAsync(okunmamis ?? false, new SayfaIstegi(sayfa ?? 1, boyut ?? 50), ct))
            .WithSummary("Oturumdaki kullanıcının bildirimlerini yeniden eskiye listeler.");

        g.MapPost("/{bildirimId:guid}/okundu", async (Guid bildirimId, BildirimService s, CancellationToken ct) =>
            {
                await s.OkunduAsync(bildirimId, ct).ConfigureAwait(false);
                return Results.NoContent();
            })
            .WithSummary("Bildirimi okundu olarak işaretler.");

        return api;
    }
}
