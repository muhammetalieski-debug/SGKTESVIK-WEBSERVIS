using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Doruk.Api.Guvenlik;
using Doruk.Application.Denetim;
using Doruk.Domain.Denetim;
using Doruk.Infrastructure.Kimlik;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace Doruk.Api.Endpoints;

internal sealed record GirisIstegi(string Eposta, string Parola);

internal sealed record TotpIstegi(string Kod, bool KurtarmaKodu = false);

internal sealed record ParolaDegistirIstegi(string MevcutParola, string YeniParola);

/// <summary>Giriş sonucu. <c>TotpGerekli</c>: ikinci adım için <c>/auth/totp</c> çağrılmalı.</summary>
internal sealed record GirisSonucu(string Durum, OturumBilgisi? Oturum);

internal sealed record OturumBilgisi(
    Guid KullaniciId,
    string Eposta,
    string AdSoyad,
    Guid? KiraciId,
    IReadOnlyList<string> Roller,
    IReadOnlyList<string> Kisitlar,
    bool TotpEtkin);

internal sealed record TotpKurulumBilgisi(string PaylasilanAnahtar, string OtpauthUri);

internal sealed record TotpEtkinlestirmeSonucu(IReadOnlyList<string> KurtarmaKodlari);

/// <summary>
/// Oturum uçları. Giriş hatalarında hesabın var olup olmadığı veya kilitli olduğu ayırt edilmez (kullanıcı adı
/// tahminini önlemek için). Başarısız denemeler sayılır ve eşik aşılınca hesap süreli kilitlenir.
/// </summary>
internal static partial class AuthEndpoints
{
    private const string GenelHata = "E-posta veya parola hatalı ya da hesap geçici olarak kilitli.";

    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auth").WithTags("Oturum");

        g.MapPost("/giris", Giris).AllowAnonymous();
        g.MapPost("/totp", Totp).AllowAnonymous();
        g.MapPost("/cikis", async (SignInManager<Kullanici> signIn, ClaimsPrincipal principal, DenetimKaydedici denetim, CancellationToken ct) =>
        {
            await signIn.SignOutAsync().ConfigureAwait(false);
            if (Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
            {
                await denetim.KaydetAsync(new DenetimOlayi("oturum.cikis", "kullanici", id.ToString()), ct).ConfigureAwait(false);
            }

            return TypedResults.NoContent();
        }).AllowAnonymous();

        // Aşağıdakiler kısıtlı oturumda da (parola değişimi / TOTP kurulumu bekleyen) kullanılabilir.
        g.MapGet("/ben", Ben).RequireAuthorization();
        g.MapPost("/parola-degistir", ParolaDegistir).RequireAuthorization();
        g.MapPost("/totp/kurulum", TotpKurulum).RequireAuthorization();
        g.MapPost("/totp/etkinlestir", TotpEtkinlestir).RequireAuthorization();

        return api;
    }

    private static async Task<Results<Ok<GirisSonucu>, ProblemHttpResult>> Giris(
        GirisIstegi istek, SignInManager<Kullanici> signIn, OzelKapsam ozel, DenetimKaydedici denetim, ILoggerFactory lf, CancellationToken ct)
    {
        var logger = lf.CreateLogger("Doruk.Oturum");
        // Kullanıcı henüz doğrulanmadığı için kiracı bilinmez: kayıt e-postayla, dar kapsamlı RLS izniyle aranır.
        using var _ = ozel.KimlikIslemiBaslat();
        var user = string.IsNullOrWhiteSpace(istek.Eposta) ? null : await signIn.UserManager.FindByEmailAsync(istek.Eposta.Trim()).ConfigureAwait(false);
        if (user is null || !user.Aktif)
        {
            LogBasarisiz(logger, "bilinmeyen-veya-pasif");
            // Denenen e-posta kişisel veridir ve kaydedilmez; yalnızca sonuç.
            await Denetle(denetim, "oturum.giris", user, DenetimSonucu.Basarisiz, new { neden = user is null ? "bilinmeyen" : "pasif" }, ct).ConfigureAwait(false);
            return Hata();
        }

        var sonuc = await signIn.PasswordSignInAsync(user, istek.Parola ?? string.Empty, isPersistent: false, lockoutOnFailure: true).ConfigureAwait(false);
        if (sonuc.RequiresTwoFactor)
        {
            await Denetle(denetim, "oturum.parola_dogrulandi", user, DenetimSonucu.Basarili, new { sonraki = "totp" }, ct).ConfigureAwait(false);
            return TypedResults.Ok(new GirisSonucu("TotpGerekli", null));
        }

        if (!sonuc.Succeeded)
        {
            var neden = sonuc.IsLockedOut ? "kilitli" : "parola";
            LogBasarisiz(logger, neden);
            await Denetle(denetim, "oturum.giris", user, DenetimSonucu.Basarisiz, new { neden }, ct).ConfigureAwait(false);
            return Hata();
        }

        var cevap = await Basarili(user, signIn, logger).ConfigureAwait(false);
        await Denetle(denetim, "oturum.giris", user, DenetimSonucu.Basarili, new { yontem = "parola" }, ct).ConfigureAwait(false);
        return TypedResults.Ok(cevap);
    }

    private static async Task<Results<Ok<GirisSonucu>, ProblemHttpResult>> Totp(
        TotpIstegi istek, SignInManager<Kullanici> signIn, OzelKapsam ozel, DenetimKaydedici denetim, ILoggerFactory lf, CancellationToken ct)
    {
        var logger = lf.CreateLogger("Doruk.Oturum");
        using var _ = ozel.KimlikIslemiBaslat();
        var user = await signIn.GetTwoFactorAuthenticationUserAsync().ConfigureAwait(false);
        if (user is null || !user.Aktif)
        {
            return Hata("İki aşamalı doğrulama oturumu bulunamadı veya süresi doldu. Yeniden giriş yapın.");
        }

        var kod = (istek.Kod ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        var sonuc = istek.KurtarmaKodu
            ? await signIn.TwoFactorRecoveryCodeSignInAsync(kod).ConfigureAwait(false)
            : await signIn.TwoFactorAuthenticatorSignInAsync(kod, isPersistent: false, rememberClient: false).ConfigureAwait(false);
        var yontem = istek.KurtarmaKodu ? "kurtarma_kodu" : "totp";
        if (!sonuc.Succeeded)
        {
            var neden = sonuc.IsLockedOut ? "kilitli" : yontem;
            LogBasarisiz(logger, neden);
            await Denetle(denetim, "oturum.giris", user, DenetimSonucu.Basarisiz, new { neden }, ct).ConfigureAwait(false);
            return Hata("Doğrulama kodu hatalı ya da hesap geçici olarak kilitli.");
        }

        var cevap = await Basarili(user, signIn, logger).ConfigureAwait(false);
        await Denetle(denetim, "oturum.giris", user, DenetimSonucu.Basarili, new { yontem }, ct).ConfigureAwait(false);
        return TypedResults.Ok(cevap);
    }

    private static async Task<GirisSonucu> Basarili(Kullanici user, SignInManager<Kullanici> signIn, ILogger logger)
    {
        user.SonGirisZamani = DateTimeOffset.UtcNow;
        await signIn.UserManager.UpdateAsync(user).ConfigureAwait(false);
        LogBasarili(logger, user.Id);
        var principal = await signIn.CreateUserPrincipalAsync(user).ConfigureAwait(false);
        var bilgi = Bilgi(principal, user);
        return new GirisSonucu(bilgi.Kisitlar.Count > 0 ? "Kisitli" : "Tamam", bilgi);
    }

    private static async Task<OturumBilgisi> Ben(ClaimsPrincipal principal, UserManager<Kullanici> users) =>
        Bilgi(principal, await users.GetUserAsync(principal).ConfigureAwait(false));

    private static async Task<Results<NoContent, ProblemHttpResult>> ParolaDegistir(
        ParolaDegistirIstegi istek, ClaimsPrincipal principal, SignInManager<Kullanici> signIn, DenetimKaydedici denetim, CancellationToken ct)
    {
        var user = await signIn.UserManager.GetUserAsync(principal).ConfigureAwait(false);
        if (user is null)
        {
            return Hata("Oturum bulunamadı.", StatusCodes.Status401Unauthorized);
        }

        if (string.Equals(istek.MevcutParola, istek.YeniParola, StringComparison.Ordinal))
        {
            return Hata("Yeni parola mevcut paroladan farklı olmalıdır.", StatusCodes.Status400BadRequest);
        }

        var sonuc = await signIn.UserManager.ChangePasswordAsync(user, istek.MevcutParola ?? string.Empty, istek.YeniParola ?? string.Empty).ConfigureAwait(false);
        if (!sonuc.Succeeded)
        {
            // Hata kodları parola içermez (ör. PasswordMismatch, PasswordTooShort).
            await Denetle(denetim, "oturum.parola_degistir", user, DenetimSonucu.Basarisiz, new { hatalar = sonuc.Errors.Select(e => e.Code).ToArray() }, ct).ConfigureAwait(false);
            return Hata(string.Join(" ", sonuc.Errors.Select(e => e.Description)), StatusCodes.Status400BadRequest);
        }

        user.ParolaDegistirmeli = false;
        await signIn.UserManager.UpdateAsync(user).ConfigureAwait(false);
        // Oturumu yeni bilgilerle yenile (kısıt claim'i kalkar; diğer oturumlar güvenlik damgasıyla düşer).
        await signIn.RefreshSignInAsync(user).ConfigureAwait(false);
        await Denetle(denetim, "oturum.parola_degistir", user, DenetimSonucu.Basarili, null, ct).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<TotpKurulumBilgisi>, ProblemHttpResult>> TotpKurulum(
        ClaimsPrincipal principal, SignInManager<Kullanici> signIn, DenetimKaydedici denetim, CancellationToken ct)
    {
        var user = await signIn.UserManager.GetUserAsync(principal).ConfigureAwait(false);
        if (user is null)
        {
            return Hata("Oturum bulunamadı.", StatusCodes.Status401Unauthorized);
        }

        if (user.TwoFactorEnabled)
        {
            return Hata("İki aşamalı doğrulama zaten etkin.", StatusCodes.Status409Conflict);
        }

        // Her kurulum isteği yeni bir anahtar üretir; etkinleştirilene kadar önceki anahtar geçersizdir.
        await signIn.UserManager.ResetAuthenticatorKeyAsync(user).ConfigureAwait(false);
        var anahtar = await signIn.UserManager.GetAuthenticatorKeyAsync(user).ConfigureAwait(false) ?? string.Empty;
        var uri = string.Format(
            CultureInfo.InvariantCulture,
            "otpauth://totp/{0}:{1}?secret={2}&issuer={0}&digits=6",
            UrlEncoder.Default.Encode("DORUK SGK"),
            UrlEncoder.Default.Encode(user.Email ?? string.Empty),
            anahtar);
        await Denetle(denetim, "oturum.totp_kurulum", user, DenetimSonucu.Basarili, null, ct).ConfigureAwait(false);
        return TypedResults.Ok(new TotpKurulumBilgisi(anahtar, uri));
    }

    private static async Task<Results<Ok<TotpEtkinlestirmeSonucu>, ProblemHttpResult>> TotpEtkinlestir(
        TotpIstegi istek, ClaimsPrincipal principal, SignInManager<Kullanici> signIn, DenetimKaydedici denetim, CancellationToken ct)
    {
        var users = signIn.UserManager;
        var user = await users.GetUserAsync(principal).ConfigureAwait(false);
        if (user is null)
        {
            return Hata("Oturum bulunamadı.", StatusCodes.Status401Unauthorized);
        }

        var kod = (istek.Kod ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal);
        var gecerli = await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, kod).ConfigureAwait(false);
        if (!gecerli)
        {
            await Denetle(denetim, "oturum.totp_etkinlestir", user, DenetimSonucu.Basarisiz, null, ct).ConfigureAwait(false);
            return Hata("Doğrulama kodu hatalı. Uygulamadaki güncel 6 haneli kodu girin.", StatusCodes.Status400BadRequest);
        }

        await users.SetTwoFactorEnabledAsync(user, true).ConfigureAwait(false);
        var kodlar = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10).ConfigureAwait(false) ?? [];
        await signIn.RefreshSignInAsync(user).ConfigureAwait(false);
        await Denetle(denetim, "oturum.totp_etkinlestir", user, DenetimSonucu.Basarili, null, ct).ConfigureAwait(false);
        return TypedResults.Ok(new TotpEtkinlestirmeSonucu([.. kodlar]));
    }

    /// <summary>Oturum olayını kullanıcının firmasının zincirine yazar (kullanıcı bilinmiyorsa sistem zincirine).</summary>
    private static Task Denetle(DenetimKaydedici denetim, string islem, Kullanici? user, DenetimSonucu sonuc, object? ayrinti, CancellationToken ct) =>
        denetim.KaydetAsync(
            new DenetimOlayi(islem, "kullanici", user?.Id.ToString())
            {
                KiraciId = user?.TenantId,
                KullaniciId = user?.Id,
                Sonuc = sonuc,
                Ayrinti = ayrinti,
            },
            ct);

    private static OturumBilgisi Bilgi(ClaimsPrincipal p, Kullanici? user) =>
        new(
            Guid.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier)!),
            user?.Email ?? string.Empty,
            p.FindFirstValue(DorukClaims.AdSoyad) ?? string.Empty,
            Guid.TryParse(p.FindFirstValue(DorukClaims.TenantId), out var t) ? t : null,
            [.. p.FindAll(ClaimTypes.Role).Select(c => c.Value).Order(StringComparer.Ordinal)],
            Kisitlar(p),
            user?.TwoFactorEnabled ?? false);

    private static List<string> Kisitlar(ClaimsPrincipal p) => [.. p.FindAll(DorukClaims.Kisit).Select(c => c.Value)];

    private static ProblemHttpResult Hata(string detay = GenelHata, int durum = StatusCodes.Status401Unauthorized) =>
        TypedResults.Problem(title: "Giriş başarısız", detail: detay, statusCode: durum);

    // E-posta loglanmaz (kişisel veri); yalnızca sonuç türü ve başarılıysa kullanıcı kimliği.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Başarısız giriş denemesi ({Neden})")]
    private static partial void LogBasarisiz(ILogger logger, string neden);

    [LoggerMessage(Level = LogLevel.Information, Message = "Başarılı giriş: {KullaniciId}")]
    private static partial void LogBasarili(ILogger logger, Guid kullaniciId);
}
