using Doruk.Application.Isyerleri;
using Doruk.Application.Kiracilar;
using Doruk.Application.Kullanicilar;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Doruk.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<KiraciService>();
        services.AddScoped<SirketService>();
        services.AddScoped<IsyeriService>();
        services.AddScoped<IsyeriYetkiService>();
        services.AddScoped<SgkKimlikService>();
        services.AddScoped<Denetim.DenetimKaydedici>();
        services.AddScoped<Denetim.DenetimService>();
        services.AddScoped<Sgk.BaglantiTestiService>();
        services.AddScoped<Bildirimler.BildirimService>();
        services.AddScoped<IceAktarma.IsyeriIceAktarmaService>();
        services.AddScoped<Vizite.ViziteSorguService>();
        services.AddScoped<Panel.PanelService>();
        services.AddScoped<Vizite.ViziteSorguYurutucu>();
        services.AddScoped<Tesvik.MevzuatService>();
        services.AddScoped<Tesvik.AphbIceAktarmaService>();
        services.AddScoped<Tesvik.TesvikAnalizService>();
        services.AddScoped<Tesvik.IsyeriProfilService>();
        services.AddScoped<Tesvik.HizmetListesiAktarmaService>();
        services.AddScoped<Tesvik.IsKazasiService>();
        services.AddScoped<Tesvik.BorcService>();
        services.AddScoped<Tesvik.Ek4Service>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
