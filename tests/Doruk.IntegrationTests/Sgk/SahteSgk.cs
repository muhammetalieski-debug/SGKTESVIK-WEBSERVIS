using System.Net;
using System.Text;
using System.Xml.Linq;

namespace Doruk.IntegrationTests.Sgk;

/// <summary>
/// Sahte WS_VİZİTE sunucusu (HTTP katmanında). WSDL'deki <c>wsLogin</c> zarfını okur ve kılavuzdaki sonuç
/// kodlarıyla yanıt verir; gelen istekleri sayar. Gerçek SGK'ya hiçbir istek gitmez.
/// </summary>
internal sealed class SahteSgkSunucusu
{
    public const string DogruSifre = "Sahte-Dogru-Sifre";
    public const string GeciciHataSifresi = "Sahte-Gecici-Hata";
    public const string KodDonenSifre = "Sahte-Kod-Donen";
    public const string Belirtec = "sahte-oturum-belirteci";

    private int _istekSayisi;

    public int IstekSayisi => Volatile.Read(ref _istekSayisi);

    /// <summary>Son istekte gelen işyeri kodu (eşleme denetimi için; gizli bilgi değildir).</summary>
    public string? SonIsyeriKodu { get; private set; }

    public HttpMessageHandler Isleyici() => new Isleyici_(this);

    private static string Yanit(string kod, string aciklama, string? belirtec) => $"""
        <soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/"><soapenv:Body><ns1:wsLoginResponse xmlns:ns1="http://service.com"><wsLoginReturn><sonucAciklama>{aciklama}</sonucAciklama><sonucKod>{kod}</sonucKod><wsToken>{belirtec}</wsToken></wsLoginReturn></ns1:wsLoginResponse></soapenv:Body></soapenv:Envelope>
        """;

    private sealed class Isleyici_(SahteSgkSunucusu sunucu) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref sunucu._istekSayisi);
            var govde = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            if (!request.Headers.TryGetValues("SOAPAction", out var eylem) || eylem.Single() != "\"wsLogin\"")
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("<faultstring>SOAPAction</faultstring>") };
            }

            var giris = XDocument.Parse(govde).Descendants(XName.Get("wsLogin", "http://service.com")).Single();
            var sifre = giris.Element("isyeriSifresi")!.Value;
            sunucu.SonIsyeriKodu = giris.Element("isyeriKodu")!.Value;
            var (durum, yanit) = sifre switch
            {
                DogruSifre => (HttpStatusCode.OK, Yanit("0", "Login başarılı. 30 dakikalık token oluşturuldu.", Belirtec)),
                GeciciHataSifresi => (HttpStatusCode.ServiceUnavailable, "gecici"),
                KodDonenSifre => (HttpStatusCode.OK, Yanit("777", "Sahte tanımsız hata", null)),
                _ => (HttpStatusCode.OK, Yanit("105", "Kullanıcı Adı , Kullanıcı Kodu veya Şifre hatalı. Tekrar deneyin", null)),
            };
            return new HttpResponseMessage(durum) { Content = new StringContent(yanit, Encoding.UTF8, "text/xml") };
        }
    }
}
