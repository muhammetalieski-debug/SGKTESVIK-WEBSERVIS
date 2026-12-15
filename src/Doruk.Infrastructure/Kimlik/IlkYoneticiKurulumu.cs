using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Doruk.Infrastructure.Kimlik;

/// <summary>
/// Hiç süper yönetici yoksa, yapılandırmada verilen e-posta ve parolayla ilkini oluşturur.
/// Parola yalnızca ortam değişkeninden okunmalıdır (<c>Kurulum__IlkYonetici__Parola</c>); ilk girişte değiştirilmesi zorunludur.
/// </summary>
public static partial class IlkYoneticiKurulumu
{
    public static async Task CalistirAsync(IServiceProvider services, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var config = sp.GetRequiredService<IConfiguration>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(IlkYoneticiKurulumu));
        var eposta = config["Kurulum:IlkYonetici:Eposta"];
        var parola = config["Kurulum:IlkYonetici:Parola"];
        if (string.IsNullOrWhiteSpace(eposta) || string.IsNullOrWhiteSpace(parola))
        {
            return;
        }

        using var _ = sp.GetRequiredService<OzelKapsam>().KurulumBaslat();
        var users = sp.GetRequiredService<UserManager<Kullanici>>();
        if ((await users.GetUsersInRoleAsync(Roller.SuperYonetici).ConfigureAwait(false)).Count > 0)
        {
            return;
        }

        var u = new Kullanici
        {
            UserName = eposta.Trim(),
            Email = eposta.Trim(),
            AdSoyad = config["Kurulum:IlkYonetici:AdSoyad"] ?? "Süper Yönetici",
            ParolaDegistirmeli = true,
            LockoutEnabled = true,
        };
        KullaniciYonetimService.Kontrol(await users.CreateAsync(u, parola).ConfigureAwait(false));
        KullaniciYonetimService.Kontrol(await users.AddToRoleAsync(u, Roller.SuperYonetici).ConfigureAwait(false));
        await sp.GetRequiredService<Application.Denetim.DenetimKaydedici>()
            .KaydetAsync(new Application.Denetim.DenetimOlayi("kurulum.ilk_yonetici", "kullanici", u.Id.ToString()), ct).ConfigureAwait(false);
        LogOlusturuldu(logger);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "İlk süper yönetici oluşturuldu. İlk girişte parola değişikliği ve TOTP kurulumu istenecek; Kurulum__IlkYonetici__Parola ortam değişkenini kaldırın.")]
    private static partial void LogOlusturuldu(ILogger logger);
}
