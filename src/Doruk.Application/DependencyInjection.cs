using Doruk.Application.Isyerleri;
using Doruk.Application.Kiracilar;
using Doruk.Application.Kullanicilar;
using Microsoft.Extensions.DependencyInjection;

namespace Doruk.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<KiraciService>();
        services.AddScoped<SirketService>();
        services.AddScoped<IsyeriService>();
        services.AddScoped<IsyeriYetkiService>();
        return services;
    }
}
