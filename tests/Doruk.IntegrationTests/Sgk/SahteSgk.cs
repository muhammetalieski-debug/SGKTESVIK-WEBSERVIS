using System.Net;
using System.Text;
using Doruk.Application.Sgk;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Sgk;
using Doruk.Integration.Sgk;

namespace Doruk.IntegrationTests.Sgk;

/// <summary>
/// Sahte SGK sunucusu (HTTP katmanında). Şifreye göre yanıt verir; gelen istekleri sayar. Gerçek SGK'ya hiçbir
/// istek gitmez. Protokol P6b'deki gerçek SOAP sözleşmesi değildir, yalnızca altyapıyı sınar.
/// </summary>
internal sealed class SahteSgkSunucusu
{
    public const string DogruSifre = "Sahte-Dogru-Sifre";
    public const string GeciciHataSifresi = "Sahte-Gecici-Hata";
    public const string KodDonenSifre = "Sahte-Kod-Donen";

    private int _istekSayisi;

    public int IstekSayisi => Volatile.Read(ref _istekSayisi);

    public HttpMessageHandler Isleyici() => new Isleyici_(this);

    private sealed class Isleyici_(SahteSgkSunucusu sunucu) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref sunucu._istekSayisi);
            var govde = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var (durum, yanit) = govde switch
            {
                _ when govde.Contains(DogruSifre, StringComparison.Ordinal) => (HttpStatusCode.OK, "<sonucKod>0</sonucKod><wsToken>sahte-oturum</wsToken>"),
                _ when govde.Contains(GeciciHataSifresi, StringComparison.Ordinal) => (HttpStatusCode.ServiceUnavailable, "gecici"),
                _ when govde.Contains(KodDonenSifre, StringComparison.Ordinal) => (HttpStatusCode.OK, "<sonucKod>777</sonucKod>"),
                _ => (HttpStatusCode.InternalServerError, "<faultstring>hatali</faultstring><sonucKod>105</sonucKod>"),
            };
            return new HttpResponseMessage(durum) { Content = new StringContent(yanit, Encoding.UTF8, "text/xml") };
        }
    }
}

/// <summary>Sahte sunucuya gerçek dayanıklılık hattından (yeniden deneme, devre kesici) giden test istemcisi.</summary>
internal sealed class SahteViziteIstemcisi(IHttpClientFactory http, SgkSecenekleri ayar) : ISgkBaglantiIstemcisi
{
    public SgkServisi Servis => SgkServisi.Vizite;

    public bool Etkin => ayar.Vizite.Etkin;

    public IReadOnlyList<SgkKimlikAlani> GerekliAlanlar { get; } = [SgkKimlikAlani.KullaniciAdi, SgkKimlikAlani.ViziteSifresi];

    public async Task<SgkGirisSonucu> GirisDeneAsync(SgkGirisBilgisi bilgi, CancellationToken ct)
    {
        var istek = $"<kullaniciAdi>{bilgi.Al(SgkKimlikAlani.KullaniciAdi)}</kullaniciAdi><isyeriSifresi>{bilgi.Al(SgkKimlikAlani.ViziteSifresi)}</isyeriSifresi>";
        using var mesaj = new HttpRequestMessage(HttpMethod.Post, "giris") { Content = new StringContent(istek, Encoding.UTF8, "text/xml") };
        var y = await SgkHttp.GonderAsync(http.CreateClient(SgkHttp.IstemciAdi(Servis)), mesaj, ct);
        if (!y.Ulasildi || y.Durum is 502 or 503 or 504)
        {
            return new SgkGirisSonucu(BaglantiSonucu.ErisimHatasi, HttpDurum: y.Durum) { Istek = istek, Yanit = y.Govde };
        }

        var kod = y.Govde!.Split("<sonucKod>")[1].Split("</sonucKod>")[0];
        var sonuc = kod switch
        {
            "0" => BaglantiSonucu.Basarili,
            "105" => BaglantiSonucu.HataliKimlik,
            _ => BaglantiSonucu.SgkHatasi,
        };
        return new SgkGirisSonucu(sonuc, kod == "0" ? null : kod, null, y.Durum) { Istek = istek, Yanit = y.Govde };
    }
}
