using System.Diagnostics;
using System.Globalization;
using System.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Doruk.Application.Sgk;
using Doruk.Application.Vizite;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Sgk;
using Doruk.Domain.Vizite;

namespace Doruk.Integration.Sgk;

/// <summary>
/// WS_VİZİTE'den açık raporları OKUR: <c>wsLogin</c> + <c>raporAramaTarihile</c>. Başka hiçbir metot çağrılmaz.
/// Sözleşme (WSDL): istek alt öğeleri ad alanısız (kullaniciAdi, isyeriKodu, wsToken, tarih: dd.MM.yyyy);
/// yanıt <c>CevapRapor</c> (sonucKod, sonucAciklama ve rapor dizileri). Kılavuza göre sonuç kodu 0 başarılı,
/// 503 "kayıt bulunamadı" (boş liste), 106 belirteç hatalı/süresi dolmuş.
/// Raporun hangi dizide (TarihSorguBean / RaporAramaTarihleBean / RaporBean) döndüğü DOĞRULANMADI; üçü de okunur.
/// Tarih biçimi DOĞRULANMADI; tanınmayan tarih boş bırakılır.
/// </summary>
internal sealed class ViziteRaporOkuyucu(IHttpClientFactory http, SgkSecenekleri ayar) : ISgkViziteOkuyucu
{
    public const string KayitYokKodu = "503";

    private static readonly string[] RaporOgeleri = ["TarihSorguBean", "RaporAramaTarihleBean", "RaporBean"];
    private static readonly string[] TarihBicimleri = ["dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd", "dd/MM/yyyy", "dd.MM.yyyy HH:mm:ss", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss"];

    public bool Etkin => ayar.Vizite.Etkin && ayar.Vizite.Adres is not null;

    public IReadOnlyList<SgkKimlikAlani> GerekliAlanlar { get; } =
        [SgkKimlikAlani.KullaniciAdi, SgkKimlikAlani.EkKullaniciKodu, SgkKimlikAlani.IsyeriSifresi];

    public async Task<ViziteOkumaSonucu> AcikRaporlariOkuAsync(SgkGirisBilgisi bilgi, DateOnly tarih, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(bilgi);
        var istemci = http.CreateClient(SgkHttp.IstemciAdi(SgkServisi.Vizite));
        var kullanici = bilgi.Al(SgkKimlikAlani.KullaniciAdi);
        var isyeriKodu = bilgi.Al(SgkKimlikAlani.EkKullaniciKodu).Trim();

        var girisYaniti = await GonderAsync(istemci, "wsLogin", ViziteBaglantiIstemcisi.Zarf(kullanici, isyeriKodu, bilgi.Al(SgkKimlikAlani.IsyeriSifresi)), ct).ConfigureAwait(false);
        var giris = ViziteBaglantiIstemcisi.Yorumla(girisYaniti) with
        {
            Istek = ViziteBaglantiIstemcisi.Zarf("***", "***", "***"),
            Yanit = ViziteBaglantiIstemcisi.BelirteciGizle(girisYaniti.Govde),
        };
        if (giris.Sonuc != BaglantiSonucu.Basarili)
        {
            return new ViziteOkumaSonucu(giris, []);
        }

        var belirtec = ViziteBaglantiIstemcisi.Oge(XDocument.Parse(girisYaniti.Govde!), "wsToken")!;
        var sure = Stopwatch.StartNew();
        var raporYaniti = await GonderAsync(istemci, "raporAramaTarihile", RaporZarfi(kullanici, isyeriKodu, belirtec, tarih), ct).ConfigureAwait(false);
        sure.Stop();
        return Yorumla(giris, raporYaniti) with { SorguHttpDurum = raporYaniti.Durum, SorguSuresi = sure.Elapsed };
    }

    internal static ViziteOkumaSonucu Yorumla(SgkGirisSonucu giris, SgkHttpYaniti y)
    {
        if (!y.Ulasildi || y.Durum is 502 or 503 or 504)
        {
            return new ViziteOkumaSonucu(giris, []) { SorguHataKodu = "HTTP", SorguMesaji = "SGK'ya ulaşılamadı." };
        }

        XDocument belge;
        try
        {
            belge = XDocument.Parse(y.Govde ?? string.Empty);
        }
        catch (XmlException)
        {
            return new ViziteOkumaSonucu(giris, []) { SorguHataKodu = "XML", SorguMesaji = "SGK yanıtı okunamadı." };
        }

        var kod = ViziteBaglantiIstemcisi.Oge(belge, "sonucKod");
        var aciklama = ViziteBaglantiIstemcisi.Oge(belge, "sonucAciklama");
        if (kod == KayitYokKodu)
        {
            return new ViziteOkumaSonucu(giris, []);
        }

        if (kod != ViziteBaglantiIstemcisi.BasariKodu)
        {
            return new ViziteOkumaSonucu(giris, []) { SorguHataKodu = kod ?? "SOAP", SorguMesaji = aciklama ?? ViziteBaglantiIstemcisi.Oge(belge, "faultstring") };
        }

        var raporlar = belge.Descendants()
            .Where(e => RaporOgeleri.Contains(e.Name.LocalName) && e.HasElements)
            .Select(Rapor)
            .Where(r => r is not null)
            .GroupBy(r => r!.MedulaRaporId)
            .Select(g => g.First()!)
            .ToList();
        return new ViziteOkumaSonucu(giris, raporlar);
    }

    private static ViziteRaporBilgisi? Rapor(XElement e)
    {
        string? A(string ad) => e.Elements().FirstOrDefault(x => x.Name.LocalName == ad) is { } x && !string.IsNullOrWhiteSpace(x.Value) ? x.Value.Trim() : null;
        var id = A("MEDULARAPORID");
        if (id is null)
        {
            return null;
        }

        var adSoyad = A("SIGORTALIADSOYAD") ?? string.Join(' ', new[] { A("AD"), A("SOYAD") }.Where(s => s is not null));
        return new ViziteRaporBilgisi(
            id,
            A("RAPORTAKIPNO"),
            A("RAPORSIRANO"),
            A("TCKIMLIKNO"),
            string.IsNullOrWhiteSpace(adSoyad) ? null : adSoyad,
            int.TryParse(A("VAKA"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null,
            A("VAKAADI"),
            A("RAPORDURUMADI") ?? A("RAPORDURUMU"),
            Tarih(A("POLIKLINIKTAR")),
            Tarih(A("ABASTAR")),
            Tarih(A("ABITTAR")),
            Tarih(A("YATRAPBASTAR")),
            Tarih(A("YATRAPBITTAR")),
            Tarih(A("ISBASKONTTAR")));
    }

    internal static DateOnly? Tarih(string? s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return null;
        }

        return DateTime.TryParseExact(s.Trim(), TarihBicimleri, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? DateOnly.FromDateTime(d) : null;
    }

    private static string RaporZarfi(string kullanici, string isyeriKodu, string belirtec, DateOnly tarih) => string.Create(CultureInfo.InvariantCulture,
        $"""<soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/" xmlns:ser="{ViziteBaglantiIstemcisi.AdAlani}"><soapenv:Body><ser:raporAramaTarihile><kullaniciAdi>{SecurityElement.Escape(kullanici)}</kullaniciAdi><isyeriKodu>{SecurityElement.Escape(isyeriKodu)}</isyeriKodu><wsToken>{SecurityElement.Escape(belirtec)}</wsToken><tarih>{tarih:dd.MM.yyyy}</tarih></ser:raporAramaTarihile></soapenv:Body></soapenv:Envelope>""");

    private static async Task<SgkHttpYaniti> GonderAsync(HttpClient istemci, string islem, string govde, CancellationToken ct)
    {
        using var istek = new HttpRequestMessage(HttpMethod.Post, (Uri?)null) { Content = new StringContent(govde, Encoding.UTF8, "text/xml") };
        istek.Headers.Add("SOAPAction", $"\"{islem}\"");
        return await SgkHttp.GonderAsync(istemci, istek, ct).ConfigureAwait(false);
    }
}
