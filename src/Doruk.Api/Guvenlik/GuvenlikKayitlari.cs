using Doruk.Application.Ortak;
using Doruk.Infrastructure.Kasa;
using Doruk.Infrastructure.Kimlik;
using Doruk.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace Doruk.Api.Guvenlik;

internal static class GuvenlikKayitlari
{
    public static IServiceCollection AddDorukGuvenlik(this IServiceCollection services, IConfiguration configuration, IHostEnvironment env)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ITenantContext, HttpTenantContext>();
        services.AddScoped<IIstekBaglami, Hosting.HttpIstekBaglami>();
        services.AddScoped<KullaniciYonetimService>();

        var parola = configuration.GetSection("Guvenlik:Parola");
        var kilit = configuration.GetSection("Guvenlik:Kilit");

        services.AddIdentityCore<Kullanici>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = parola.GetValue("EnAzUzunluk", 12);
                o.Password.RequiredUniqueChars = parola.GetValue("EnAzFarkliKarakter", 4);
                o.Password.RequireDigit = parola.GetValue("Rakam", true);
                o.Password.RequireLowercase = parola.GetValue("KucukHarf", true);
                o.Password.RequireUppercase = parola.GetValue("BuyukHarf", true);
                o.Password.RequireNonAlphanumeric = parola.GetValue("OzelKarakter", false);
                o.Lockout.AllowedForNewUsers = true;
                o.Lockout.MaxFailedAccessAttempts = kilit.GetValue("BasarisizDeneme", 5);
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(kilit.GetValue("SureDakika", 15));
                o.SignIn.RequireConfirmedAccount = false;
            })
            .AddRoles<Rol>()
            .AddEntityFrameworkStores<DorukDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddClaimsPrincipalFactory<DorukClaimsFactory>()
            .AddErrorDescriber<TurkceIdentityHatalari>();

        // Rol veya pasifleştirme değişiklikleri açık oturumlara en geç bu aralıkta yansır.
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(5));

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        var oturumDakika = configuration.GetValue("Guvenlik:OturumDakika", 30);
        services.ConfigureApplicationCookie(o => CerezAyarla(o, "doruk.oturum", TimeSpan.FromMinutes(oturumDakika), env));
        services.Configure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(
            IdentityConstants.TwoFactorUserIdScheme, o => CerezAyarla(o, "doruk.ikiasama", TimeSpan.FromMinutes(5), env));

        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("Doruk")))
        {
            // Oturum çerezlerini şifreleyen anahtarlar veritabanında saklanır (yeniden başlatma ve çok örnekli kurulum).
            // Anahtarlar veritabanına yazılmadan önce kasadaki sistem veri anahtarıyla şifrelenir.
            services.AddDataProtection().SetApplicationName("Doruk").PersistKeysToDbContext<DorukDbContext>();
            services.AddDorukKasaXmlSifreleme();
        }

        services.AddAuthorizationBuilder()
            .AddPolicy(Politikalar.Kullanici, p => Kisitsiz(p))
            .AddPolicy(Politikalar.SuperYonetici, p => Kisitsiz(p).RequireRole(Roller.SuperYonetici))
            .AddPolicy(Politikalar.KiraciYonetimi, p => Kisitsiz(p).RequireClaim(DorukClaims.TenantId).RequireRole(Roller.KiraciYoneticisi))
            .AddPolicy(Politikalar.KullaniciYonetimi, p => Kisitsiz(p).RequireRole(Roller.KiraciYoneticisi, Roller.SuperYonetici))
            .AddPolicy(Politikalar.KiraciUyesi, p => Kisitsiz(p).RequireClaim(DorukClaims.TenantId));

        return services;
    }

    private static AuthorizationPolicyBuilder Kisitsiz(AuthorizationPolicyBuilder p) =>
        p.RequireAuthenticatedUser().RequireAssertion(c => !c.User.HasClaim(x => x.Type == DorukClaims.Kisit));

    private static void CerezAyarla(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions o, string ad, TimeSpan sure, IHostEnvironment env)
    {
        o.Cookie.Name = ad;
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = env.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        o.ExpireTimeSpan = sure;
        o.SlidingExpiration = true;
        // API: yönlendirme yerine durum kodu.
        o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
    }
}
