using Doruk.Application.Ortak;
using Microsoft.AspNetCore.Authentication;

namespace Doruk.Api.Guvenlik;

internal static class GuvenlikKayitlari
{
    public static IServiceCollection AddDorukGuvenlik(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ITenantContext, HttpTenantContext>();

        services.AddAuthentication(KimlikDogrulamaYokHandler.Sema)
            .AddScheme<AuthenticationSchemeOptions, KimlikDogrulamaYokHandler>(KimlikDogrulamaYokHandler.Sema, null);

        services.AddAuthorizationBuilder()
            .AddPolicy(Politikalar.SuperYonetici, p => p.RequireAuthenticatedUser().RequireRole(Roller.SuperYonetici))
            .AddPolicy(Politikalar.KiraciYonetimi, p => p.RequireAuthenticatedUser()
                .RequireClaim(DorukClaims.TenantId)
                .RequireRole(Roller.KiraciYoneticisi, Roller.SuperYonetici))
            .AddPolicy(Politikalar.KiraciUyesi, p => p.RequireAuthenticatedUser().RequireClaim(DorukClaims.TenantId))
            .SetFallbackPolicy(null);

        return services;
    }
}
