using Doruk.Api.Guvenlik;
using Doruk.Application.Ortak;
using Doruk.Infrastructure.Kimlik;

namespace Doruk.Api.Endpoints;

internal static class KullaniciEndpoints
{
    public static RouteGroupBuilder MapKullaniciEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/kullanicilar").WithTags("Kullanıcılar").RequireAuthorization(Politikalar.KullaniciYonetimi);

        g.MapGet("/", (KullaniciYonetimService s, int? sayfa, int? boyut, Guid? kiraciId, CancellationToken ct) =>
                s.ListeleAsync(new SayfaIstegi(sayfa ?? 1, boyut ?? 50), kiraciId, ct))
            .WithSummary("Kiracı yöneticisi kendi kiracısının, süper yönetici istenen kiracının kullanıcılarını listeler.");

        g.MapGet("/{id:guid}", (Guid id, KullaniciYonetimService s, CancellationToken ct) => s.GetirAsync(id, ct))
            .WithName("KullaniciGetir");

        g.MapPost("/", async (KullaniciOlustur komut, KullaniciYonetimService s, CancellationToken ct) =>
            {
                var k = await s.OlusturAsync(komut, ct).ConfigureAwait(false);
                return TypedResults.CreatedAtRoute(k, "KullaniciGetir", new { id = k.Id });
            })
            .WithSummary("Geçici parolayla kullanıcı oluşturur; kullanıcı ilk girişte parolasını değiştirmek zorundadır.");

        g.MapPut("/{id:guid}", (Guid id, KullaniciGuncelle komut, KullaniciYonetimService s, CancellationToken ct) =>
            s.GuncelleAsync(id, komut, ct));

        g.MapPost("/{id:guid}/kilit-ac", async (Guid id, KullaniciYonetimService s, CancellationToken ct) =>
        {
            await s.KilidiAcAsync(id, ct).ConfigureAwait(false);
            return TypedResults.NoContent();
        });

        g.MapPost("/{id:guid}/parola-sifirla", async (Guid id, ParolaSifirla komut, KullaniciYonetimService s, CancellationToken ct) =>
            {
                await s.ParolaSifirlaAsync(id, komut, ct).ConfigureAwait(false);
                return TypedResults.NoContent();
            })
            .WithSummary("Yeni geçici parola verir; kilidi açar, açık oturumları düşürür, ilk girişte parola değişimi zorunludur.");

        g.MapPost("/{id:guid}/iki-asamali-sifirla", async (Guid id, KullaniciYonetimService s, CancellationToken ct) =>
            {
                await s.IkiAsamaliSifirlaAsync(id, ct).ConfigureAwait(false);
                return TypedResults.NoContent();
            })
            .WithSummary("İki aşamalı doğrulamayı kapatır; zorunluysa kullanıcı bir sonraki girişte yeniden kurar.");

        g.MapGet("/{id:guid}/isyeri-yetkileri", (Guid id, KullaniciYonetimService s, CancellationToken ct) =>
                s.YetkileriGetirAsync(id, ct))
            .RequireAuthorization(Politikalar.KiraciYonetimi);

        g.MapPut("/{id:guid}/isyeri-yetkileri", (Guid id, IReadOnlyList<IsyeriYetkisiDto> yetkiler, KullaniciYonetimService s, CancellationToken ct) =>
                s.YetkileriAyarlaAsync(id, yetkiler, ct))
            .RequireAuthorization(Politikalar.KiraciYonetimi)
            .WithSummary("İşyeri yetkilerini verilen listeyle değiştirir. SORGU her yetkide vardır; YAZMA Uzman/Onaylayıcı, ONAY yalnızca Onaylayıcı için.");

        return api;
    }
}
