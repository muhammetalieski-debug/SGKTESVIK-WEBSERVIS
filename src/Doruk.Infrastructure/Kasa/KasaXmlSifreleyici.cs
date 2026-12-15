using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.DependencyInjection;

namespace Doruk.Infrastructure.Kasa;

/// <summary>
/// Oturum çerezi anahtarlarını (ASP.NET Data Protection) veritabanına yazmadan önce sistem veri anahtarıyla şifreler.
/// Veritabanı yedeğini ele geçiren biri kasa olmadan sahte oturum çerezi üretemez.
/// </summary>
internal sealed class KasaXmlSifreleyici(SistemAnahtarHalkasi halka) : IXmlEncryptor
{
    internal const string ElemanAdi = "kasaSifreli";
    internal const string Baglam = "dataprotection";

    public EncryptedXmlInfo Encrypt(XElement plaintextElement)
    {
        ArgumentNullException.ThrowIfNull(plaintextElement);
        var (surum, anahtar) = halka.Aktif();
        var duz = Encoding.UTF8.GetBytes(plaintextElement.ToString(SaveOptions.DisableFormatting));
        try
        {
            var sifreli = GizliVeriBicimi.Sifrele(anahtar, surum, null, Baglam, duz);
            return new EncryptedXmlInfo(new XElement(ElemanAdi, Convert.ToBase64String(sifreli)), typeof(KasaXmlCozucu));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(duz);
        }
    }
}

/// <summary><see cref="KasaXmlSifreleyici"/> ile şifrelenmiş anahtar XML'ini çözer (Data Protection tarafından oluşturulur).</summary>
public sealed class KasaXmlCozucu(IServiceProvider services) : IXmlDecryptor
{
    public XElement Decrypt(XElement encryptedElement)
    {
        ArgumentNullException.ThrowIfNull(encryptedElement);
        var halka = services.GetRequiredService<SistemAnahtarHalkasi>();
        var sifreli = Convert.FromBase64String(encryptedElement.Value);
        var duz = GizliVeriBicimi.Coz(halka.Al(GizliVeriBicimi.Surum(sifreli)), null, KasaXmlSifreleyici.Baglam, sifreli);
        try
        {
            return XElement.Parse(Encoding.UTF8.GetString(duz));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(duz);
        }
    }
}

/// <summary>P3'te şifresiz yazılmış anahtar XML'lerini yerinde şifreler; mevcut oturumlar geçerli kalır.</summary>
internal static class DataProtectionXmlGocu
{
    private static readonly XNamespace Ad = "http://schemas.asp.net/2015/03/dataProtection";

    /// <summary>Şifrelenmesi gereken öğe varsa şifreli XML'i, yoksa <c>null</c> döner.</summary>
    public static string? Sifrele(string xml, IXmlEncryptor sifreleyici)
    {
        var kok = XElement.Parse(xml);
        var hedefler = kok.DescendantsAndSelf()
            .Where(e => string.Equals((string?)e.Attribute(Ad + "requiresEncryption"), "true", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (hedefler.Count == 0)
        {
            return null;
        }

        foreach (var hedef in hedefler)
        {
            var bilgi = sifreleyici.Encrypt(new XElement(hedef));
            hedef.ReplaceWith(new XElement(Ad + "encryptedSecret",
                new XAttribute("decryptorType", bilgi.DecryptorType.AssemblyQualifiedName!),
                bilgi.EncryptedElement));
        }

        return kok.ToString(SaveOptions.DisableFormatting);
    }
}
