using Doruk.Infrastructure.Kimlik;
using Doruk.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Doruk.Infrastructure.Kasa;

/// <summary>
/// Uygulama açılışında kasayı doğrular, sistem veri anahtarlarını yükler ve P4 öncesinden kalan şifresiz
/// belirteçleri ve oturum anahtarlarını şifreler (bir defalık geçiş; sonraki açılışlarda iş bulmaz).
/// </summary>
public static partial class KasaBaslatici
{
    /// <summary>Yapılandırma hatalarında uygulamanın başlamasını engeller.</summary>
    public static void Dogrula(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var ayar = services.GetRequiredService<KasaSecenekleri>();
        var env = services.GetRequiredService<IHostEnvironment>();
        var veritabani = !string.IsNullOrWhiteSpace(services.GetRequiredService<IConfiguration>().GetConnectionString("Doruk"));

        if (ayar.Saglayici == KasaSaglayici.Yerel && !env.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Kasa:Saglayici=Yerel yalnızca geliştirme (Development) ortamında kullanılabilir. Canlıda Dpapi veya Vault seçin.");
        }

        if (veritabani && ayar.Saglayici == KasaSaglayici.Yok)
        {
            throw new InvalidOperationException(
                "Anahtar kasası yapılandırılmadı. Kasa__Saglayici=Dpapi (Windows/IIS) veya Vault (Linux/Docker) olmalıdır; " +
                "geliştirmede Kasa__Saglayici=Yerel ve Kasa__Yerel__Anahtar kullanılabilir. Bkz. docs/kurulum.");
        }

        if (ayar.Saglayici == KasaSaglayici.Vault && !Uri.TryCreate(ayar.Vault.Adres, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("Kasa:Vault:Adres geçerli bir adres olmalıdır.");
        }

        // Sağlayıcıyı oluştur: DPAPI'nin Windows dışında seçilmesi gibi hatalar burada yakalanır.
        _ = services.GetRequiredService<IAnahtarKasasi>();
    }

    public static async Task CalistirAsync(IServiceProvider services, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (string.IsNullOrWhiteSpace(services.GetRequiredService<IConfiguration>().GetConnectionString("Doruk")))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(KasaBaslatici));
        using var _ = sp.GetRequiredService<OzelKapsam>().KurulumBaslat();

        await sp.GetRequiredService<VeriAnahtariDeposu>().SistemAnahtarlariniYukleAsync(ct).ConfigureAwait(false);

        var db = sp.GetRequiredService<DorukDbContext>();
        var koruyucu = sp.GetRequiredService<GizliVeriKoruyucu>();

        var belirtecler = await (
                from t in db.UserTokens
                join u in db.Users on t.UserId equals u.Id
                where t.Value != null && !t.Value.StartsWith(GizliVeriBicimi.MetinOneki)
                select new { Belirtec = t, u.TenantId })
            .ToListAsync(ct).ConfigureAwait(false);
        foreach (var b in belirtecler)
        {
            b.Belirtec.Value = await koruyucu.MetinSifreleAsync(b.TenantId,
                DorukUserStore.Baglam(b.Belirtec.UserId, b.Belirtec.LoginProvider, b.Belirtec.Name), b.Belirtec.Value!, ct).ConfigureAwait(false);
        }

        IXmlEncryptor sifreleyici = new KasaXmlSifreleyici(sp.GetRequiredService<SistemAnahtarHalkasi>());
        var anahtarSayisi = 0;
        foreach (var k in await db.DataProtectionKeys.ToListAsync(ct).ConfigureAwait(false))
        {
            if (k.Xml is not null && DataProtectionXmlGocu.Sifrele(k.Xml, sifreleyici) is { } yeni)
            {
                k.Xml = yeni;
                anahtarSayisi++;
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        if (belirtecler.Count + anahtarSayisi > 0)
        {
            LogGecis(logger, belirtecler.Count, anahtarSayisi);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kasa geçişi: {Belirtec} kullanıcı belirteci ve {Anahtar} oturum anahtarı şifrelendi.")]
    private static partial void LogGecis(ILogger logger, int belirtec, int anahtar);
}
