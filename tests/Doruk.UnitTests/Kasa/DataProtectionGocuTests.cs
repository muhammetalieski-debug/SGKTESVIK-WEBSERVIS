using System.Security.Cryptography;
using Doruk.Infrastructure.Kasa;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Doruk.UnitTests.Kasa;

public sealed class DataProtectionGocuTests : IDisposable
{
    private readonly DirectoryInfo _dizin = Directory.CreateTempSubdirectory("doruk-dp-");

    public void Dispose() => _dizin.Delete(recursive: true);

    [Fact]
    public void Sifresiz_anahtar_yerinde_sifrelenir_ve_eski_veriler_cozulmeye_devam_eder()
    {
        // P3 durumu: anahtar şifresiz yazılır.
        string korunan;
        using (var eski = new ServiceCollection().Also(s => s.AddDataProtection().SetApplicationName("Doruk").PersistKeysToFileSystem(_dizin)).BuildServiceProvider())
        {
            korunan = eski.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("oturum-verisi");
        }

        var dosya = Assert.Single(_dizin.GetFiles("*.xml"));
        var oncesi = File.ReadAllText(dosya.FullName);
        var anahtarDegeri = System.Xml.Linq.XElement.Parse(oncesi).Descendants("value").Single().Value;

        var halka = new SistemAnahtarHalkasi();
        halka.Ekle(1, RandomNumberGenerator.GetBytes(32), aktif: true);
        var sonrasi = DataProtectionXmlGocu.Sifrele(oncesi, new KasaXmlSifreleyici(halka));
        Assert.NotNull(sonrasi);
        Assert.DoesNotContain(anahtarDegeri, sonrasi, StringComparison.Ordinal);
        Assert.Null(DataProtectionXmlGocu.Sifrele(sonrasi, new KasaXmlSifreleyici(halka))); // ikinci kez iş yok
        File.WriteAllText(dosya.FullName, sonrasi);

        using var yeni = new ServiceCollection()
            .Also(s => s.AddSingleton(halka))
            .Also(s => s.AddDataProtection().SetApplicationName("Doruk").PersistKeysToFileSystem(_dizin))
            .Also(s => s.AddSingleton<IConfigureOptions<KeyManagementOptions>>(sp =>
                new ConfigureOptions<KeyManagementOptions>(o => o.XmlEncryptor = new KasaXmlSifreleyici(halka))))
            .BuildServiceProvider();
        Assert.Equal("oturum-verisi", yeni.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Unprotect(korunan));
    }
}

internal static class ServiceCollectionDeneme
{
    public static IServiceCollection Also(this IServiceCollection s, Action<IServiceCollection> a)
    {
        a(s);
        return s;
    }
}
