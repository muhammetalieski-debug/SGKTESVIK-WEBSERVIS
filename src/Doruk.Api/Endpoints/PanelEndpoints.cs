using Doruk.Api.Guvenlik;
using Doruk.Application.Ortak;
using Doruk.Application.Panel;

namespace Doruk.Api.Endpoints;

internal static class PanelEndpoints
{
    public static RouteGroupBuilder MapPanelEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/panel")
            .WithTags("Panel")
            .RequireAuthorization(Politikalar.KiraciUyesi);

        g.MapGet("/ozet", (PanelService s, CancellationToken ct) => s.OzetAsync(ct))
            .WithSummary("Ana sayfa göstergeleri: işyeri ve giriş bilgisi sayıları, Vizite bağlantı durumu, rapor ve işbaşı kontrol sayıları, son toplu sorgu.");

        g.MapGet("/isyerleri", (PanelService s, string? ara, IsyeriDurumFiltresi? durum, int? sayfa, int? boyut, CancellationToken ct) =>
                s.IsyerleriAsync(ara, durum ?? IsyeriDurumFiltresi.Tumu, new SayfaIstegi(sayfa ?? 1, boyut ?? 50), ct))
            .WithSummary("İşyerleri ve SGK durumları (giriş bilgisi hangi alanlarda dolu, son Vizite sonucu, kilit, rapor sayısı). Şifre veya kod değeri dönmez.");

        return api;
    }
}
