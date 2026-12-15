using System.Globalization;
using System.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Doruk.Application.Sgk;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Sgk;

namespace Doruk.Integration.Sgk;

/// <summary>
/// WS_VİZİTE bağlantı testi: yalnızca <c>wsLogin</c> çağrılır. Sözleşme kaynakları:
/// <list type="bullet">
/// <item>WSDL (uyg.sgk.gov.tr/Ws_Vizite/services/ViziteGonder?wsdl): SOAP 1.1 document/literal, hedef ad alanı
/// <c>http://service.com</c>, alt öğeler ad alanısız, SOAPAction = işlem adı.</item>
/// <item>Kılavuz (SGK duyurusu 14.09.2022): kullanıcı kodu CHAR(11), işyeri kodu DECIMAL(4), şifre; sonuç kodu 0
/// başarılı (30 dakikalık belirteç), 105 kullanıcı adı/kodu/şifre hatalı.</item>
/// </list>
/// Kasa eşlemesi (kullanıcı kararı, 2026-12-15): kullanıcı adı ← kullanıcı kodu, işyeri kodu ← ek kod, şifre ←
/// işyeri şifresi. 15.12.2026'da canlı SGK ile HTTPS uçta doğrulandı (sonuç kodu 0, belirteç döndü).
/// Dönen belirteç saklanmaz; Vizite'de oturum kapatma metodu yoktur, belirteç 30 dakikada kendiliğinden düşer.
/// </summary>
internal sealed class ViziteBaglantiIstemcisi(IHttpClientFactory http, SgkSecenekleri ayar) : ISgkBaglantiIstemcisi
{
    public const string AdAlani = "http://service.com";
    public const string BasariKodu = "0";
    public const string HataliKimlikKodu = "105";

    private const string SoapAdAlani = "http://schemas.xmlsoap.org/soap/envelope/";

    public SgkServisi Servis => SgkServisi.Vizite;

    public bool Etkin => ayar.Vizite.Etkin && ayar.Vizite.Adres is not null;

    public IReadOnlyList<SgkKimlikAlani> GerekliAlanlar { get; } =
        [SgkKimlikAlani.KullaniciAdi, SgkKimlikAlani.EkKullaniciKodu, SgkKimlikAlani.IsyeriSifresi];

    public async Task<SgkGirisSonucu> GirisDeneAsync(SgkGirisBilgisi bilgi, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(bilgi);
        var govde = Zarf(bilgi.Al(SgkKimlikAlani.KullaniciAdi), bilgi.Al(SgkKimlikAlani.EkKullaniciKodu).Trim(), bilgi.Al(SgkKimlikAlani.IsyeriSifresi));
        var logIstegi = Zarf("***", "***", "***");

        using var istek = new HttpRequestMessage(HttpMethod.Post, (Uri?)null)
        {
            Content = new StringContent(govde, Encoding.UTF8, "text/xml"),
        };
        istek.Headers.Add("SOAPAction", "\"wsLogin\"");

        var y = await SgkHttp.GonderAsync(http.CreateClient(SgkHttp.IstemciAdi(Servis)), istek, ct).ConfigureAwait(false);
        return Yorumla(y) with { Istek = logIstegi, Yanit = BelirteciGizle(y.Govde) };
    }

    /// <summary>SGK yanıtını sonuca çevirir. Yalnızca öğe adlarına bakılır (ad alanı önekleri SGK'ya bırakılır).</summary>
    internal static SgkGirisSonucu Yorumla(SgkHttpYaniti y)
    {
        if (!y.Ulasildi || y.Durum is 502 or 503 or 504)
        {
            return new SgkGirisSonucu(BaglantiSonucu.ErisimHatasi, HttpDurum: y.Durum);
        }

        XDocument belge;
        try
        {
            belge = XDocument.Parse(y.Govde ?? string.Empty);
        }
        catch (XmlException)
        {
            return new SgkGirisSonucu(BaglantiSonucu.ErisimHatasi, SgkMesaji: "SGK yanıtı okunamadı.", HttpDurum: y.Durum);
        }

        var kod = Oge(belge, "sonucKod");
        var aciklama = Oge(belge, "sonucAciklama");
        if (kod is null)
        {
            // SOAP hatası (fault) veya beklenmeyen yanıt: hata metni log için tutulur, kod tanımsızdır.
            var hata = Oge(belge, "faultstring");
            return new SgkGirisSonucu(BaglantiSonucu.SgkHatasi, SgkMesaji: hata ?? "SGK yanıtında sonuç kodu yok.", HttpDurum: y.Durum);
        }

        var sonuc = kod switch
        {
            BasariKodu when !string.IsNullOrWhiteSpace(Oge(belge, "wsToken")) => BaglantiSonucu.Basarili,
            HataliKimlikKodu => BaglantiSonucu.HataliKimlik,
            _ => BaglantiSonucu.SgkHatasi,
        };
        return new SgkGirisSonucu(sonuc, sonuc == BaglantiSonucu.Basarili ? null : kod, aciklama, y.Durum);
    }

    internal static string? Oge(XDocument belge, string ad) =>
        belge.Descendants().FirstOrDefault(e => e.Name.LocalName == ad && !e.HasElements)?.Value.Trim();

    internal static string Zarf(string kullanici, string isyeriKodu, string sifre) => string.Create(CultureInfo.InvariantCulture, $"""
        <soapenv:Envelope xmlns:soapenv="{SoapAdAlani}" xmlns:ser="{AdAlani}"><soapenv:Body><ser:wsLogin><kullaniciAdi>{SecurityElement.Escape(kullanici)}</kullaniciAdi><isyeriKodu>{SecurityElement.Escape(isyeriKodu)}</isyeriKodu><isyeriSifresi>{SecurityElement.Escape(sifre)}</isyeriSifresi></ser:wsLogin></soapenv:Body></soapenv:Envelope>
        """);

    /// <summary>Yanıttaki oturum belirtecini gizler (log maskelemesine ek güvence).</summary>
    internal static string? BelirteciGizle(string? govde)
    {
        if (string.IsNullOrEmpty(govde))
        {
            return govde;
        }

        try
        {
            var belge = XDocument.Parse(govde);
            foreach (var e in belge.Descendants().Where(e => e.Name.LocalName.Contains("token", StringComparison.OrdinalIgnoreCase) && !e.HasElements))
            {
                e.Value = "***";
            }

            return belge.ToString(SaveOptions.DisableFormatting);
        }
        catch (XmlException)
        {
            // Okunamayan yanıt yine de log maskeleyiciden geçer; belirteç öğesi biçimi tanınamazsa saklanmaz.
            return govde.Contains("token", StringComparison.OrdinalIgnoreCase) ? null : govde;
        }
    }
}
