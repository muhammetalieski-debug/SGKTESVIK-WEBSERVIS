using Doruk.Application.Kasa;
using Doruk.Infrastructure.Kimlik;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Doruk.Infrastructure.Kasa;

public static class KasaKayitlari
{
    internal const string VaultIstemcisi = "doruk-vault";

    internal static IServiceCollection AddDorukKasa(this IServiceCollection services, IConfiguration configuration)
    {
        var ayar = configuration.GetSection(KasaSecenekleri.Bolum).Get<KasaSecenekleri>() ?? new KasaSecenekleri();
        services.AddSingleton(ayar);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SistemAnahtarHalkasi>();
        services.AddSingleton<VeriAnahtariOnbellegi>();
        services.AddHttpClient(VaultIstemcisi, c =>
        {
            if (Uri.TryCreate(ayar.Vault.Adres, UriKind.Absolute, out var adres))
            {
                c.BaseAddress = new Uri(adres.ToString().TrimEnd('/') + "/");
            }

            c.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddSingleton<IAnahtarKasasi>(sp => KasaOlustur(ayar, sp));
        services.AddScoped<VeriAnahtariDeposu>();
        services.AddScoped<GizliVeriKoruyucu>();
        services.AddScoped<IGizliVeriKoruyucu>(sp => sp.GetRequiredService<GizliVeriKoruyucu>());
        services.AddScoped<AnahtarYenilemeService>();

        // TOTP anahtarı ve kurtarma kodları şifreli saklanır.
        services.Replace(ServiceDescriptor.Scoped<IUserStore<Kullanici>, DorukUserStore>());
        return services;
    }

    /// <summary>Oturum çerezi anahtarlarını (Data Protection) sistem veri anahtarıyla şifreler.</summary>
    public static IServiceCollection AddDorukKasaXmlSifreleme(this IServiceCollection services)
    {
        services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(sp => new ConfigureOptions<KeyManagementOptions>(o =>
            o.XmlEncryptor = new KasaXmlSifreleyici(sp.GetRequiredService<SistemAnahtarHalkasi>())));
        return services;
    }

    private static IAnahtarKasasi KasaOlustur(KasaSecenekleri ayar, IServiceProvider sp) => ayar.Saglayici switch
    {
        KasaSaglayici.Dpapi => OperatingSystem.IsWindows()
            ? new DpapiAnahtarKasasi(ayar.Dpapi.Entropi)
            : throw new InvalidOperationException("Kasa:Saglayici=Dpapi yalnızca Windows'ta kullanılabilir. Linux/Docker için Vault seçin."),
        KasaSaglayici.Vault => new VaultAnahtarKasasi(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(VaultIstemcisi), ayar.Vault, sp.GetRequiredService<TimeProvider>()),
        KasaSaglayici.Yerel => new YerelAnahtarKasasi(YerelAnahtar(ayar.Yerel.Anahtar)),
        _ => new YapilandirilmamisKasa(),
    };

    private static byte[] YerelAnahtar(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            throw new InvalidOperationException("Kasa:Yerel:Anahtar tanımlı değil (32 bayt, base64; örn. openssl rand -base64 32).");
        }

        try
        {
            return Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("Kasa:Yerel:Anahtar geçerli base64 değil.");
        }
    }
}
