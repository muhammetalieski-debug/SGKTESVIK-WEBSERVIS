using Doruk.Api.Guvenlik;
using Doruk.Application.Denetim;
using Doruk.Application.Ortak;
using Doruk.Domain.Denetim;

namespace Doruk.Api.Endpoints;

internal static class DenetimEndpoints
{
    public static RouteGroupBuilder MapDenetimEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/denetim", (
                DenetimService s,
                int? sayfa,
                int? boyut,
                DateTimeOffset? baslangic,
                DateTimeOffset? bitis,
                Guid? kullaniciId,
                Guid? isyeriId,
                string? islem,
                DenetimSonucu? sonuc,
                Guid? kiraciId,
                CancellationToken ct) =>
                s.ListeleAsync(new DenetimSorgusu(baslangic, bitis, kullaniciId, isyeriId, islem, sonuc, kiraciId), new SayfaIstegi(sayfa ?? 1, boyut ?? 50), ct))
            .WithTags("Denetim")
            .WithSummary("Denetim kayıtlarını yeniden eskiye listeler. Kiracı yöneticisi yalnızca kendi firmasını görür; 'islem' nokta ile biterse önek olarak aranır (ör. 'oturum.').")
            .RequireAuthorization(Politikalar.KullaniciYonetimi);

        api.MapPost("/yonetim/denetim/dogrula", (DenetimService s, CancellationToken ct) => s.DogrulaAsync(ct))
            .WithTags("Yönetim")
            .WithSummary("Tüm denetim zincirlerinin özetlerini yeniden hesaplar; bozulan ilk kaydı bildirir. Yalnızca süper yönetici.")
            .RequireAuthorization(Politikalar.SuperYonetici);

        return api;
    }
}
