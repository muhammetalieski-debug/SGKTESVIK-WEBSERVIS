using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Doruk.Domain.Ortak;

namespace Doruk.Application.IceAktarma;

/// <summary>
/// Excel (.xlsx, ilk sayfa) veya CSV (noktalı virgül ya da virgül ayraçlı, UTF-8) dosyasını satırlara çevirir.
/// Harici kütüphane kullanılmaz; formüller hesaplanmaz, hücrenin kayıtlı değeri okunur.
/// </summary>
public static class TabloOkuyucu
{
    public const int AzamiSatir = 5000;

    /// <summary>APHB / hizmet listesi gibi büyük dosyalar için üst sınır.</summary>
    public const int BuyukDosyaAzamiSatir = 250_000;

    public static IReadOnlyList<string[]> Oku(Stream akis, string dosyaAdi) => Oku(akis, dosyaAdi, AzamiSatir);

    public static IReadOnlyList<string[]> Oku(Stream akis, string dosyaAdi, int azamiSatir)
    {
        ArgumentNullException.ThrowIfNull(akis);
        ArgumentNullException.ThrowIfNull(dosyaAdi);
        var uzanti = Path.GetExtension(dosyaAdi).ToUpperInvariant();
        var satirlar = uzanti switch
        {
            ".XLSX" => Xlsx(akis, azamiSatir),
            ".CSV" or ".TXT" => Csv(akis),
            _ => throw new DomainException("Dosya .xlsx veya .csv olmalıdır."),
        };
        if (satirlar.Count > azamiSatir + 1)
        {
            throw new DomainException($"Dosyada en fazla {azamiSatir:N0} satır olabilir.");
        }

        return satirlar.Where(s => s.Any(h => !string.IsNullOrWhiteSpace(h))).ToList();
    }

    private static List<string[]> Csv(Stream akis)
    {
        using var okuyucu = new StreamReader(akis, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var metin = okuyucu.ReadToEnd();
        var ilkSatir = metin.Split('\n', 2)[0];
        var ayrac = ilkSatir.Count(c => c == ';') >= ilkSatir.Count(c => c == ',') ? ';' : ',';
        var satirlar = new List<string[]>();
        var hucreler = new List<string>();
        var hucre = new StringBuilder();
        var tirnak = false;
        for (var i = 0; i < metin.Length; i++)
        {
            var c = metin[i];
            if (tirnak)
            {
                if (c == '"' && i + 1 < metin.Length && metin[i + 1] == '"')
                {
                    hucre.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    tirnak = false;
                }
                else
                {
                    hucre.Append(c);
                }
            }
            else if (c == '"')
            {
                tirnak = true;
            }
            else if (c == ayrac)
            {
                hucreler.Add(hucre.ToString());
                hucre.Clear();
            }
            else if (c == '\n')
            {
                hucreler.Add(hucre.ToString().TrimEnd('\r'));
                hucre.Clear();
                satirlar.Add([.. hucreler]);
                hucreler.Clear();
            }
            else
            {
                hucre.Append(c);
            }
        }

        if (hucre.Length > 0 || hucreler.Count > 0)
        {
            hucreler.Add(hucre.ToString().TrimEnd('\r'));
            satirlar.Add([.. hucreler]);
        }

        return satirlar;
    }

    private static List<string[]> Xlsx(Stream akis, int azamiSatir)
    {
        try
        {
            using var zip = new ZipArchive(akis, ZipArchiveMode.Read);
            XNamespace s = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";

            var ortak = new List<string>();
            if (zip.GetEntry("xl/sharedStrings.xml") is { } ss)
            {
                ortak.AddRange(Yukle(ss).Root!.Elements(s + "si").Select(si => string.Concat(si.Descendants(s + "t").Select(t => t.Value))));
            }

            // İlk sayfanın yolu çalışma kitabı ilişkilerinden bulunur.
            var kitap = Yukle(zip.GetEntry("xl/workbook.xml") ?? throw Gecersiz());
            var ilkSayfaId = kitap.Root!.Element(s + "sheets")?.Elements(s + "sheet").FirstOrDefault()?.Attribute(r + "id")?.Value;
            var yol = "xl/worksheets/sheet1.xml";
            if (ilkSayfaId is not null && zip.GetEntry("xl/_rels/workbook.xml.rels") is { } rels)
            {
                var hedef = Yukle(rels).Root!.Elements(rel + "Relationship").FirstOrDefault(e => e.Attribute("Id")?.Value == ilkSayfaId)?.Attribute("Target")?.Value;
                if (hedef is not null)
                {
                    yol = hedef.StartsWith('/') ? hedef.TrimStart('/') : "xl/" + hedef;
                }
            }

            var sayfa = Yukle(zip.GetEntry(yol) ?? throw Gecersiz());
            var satirlar = new List<string[]>();
            foreach (var row in sayfa.Descendants(s + "row"))
            {
                var hucreler = new SortedDictionary<int, string>();
                foreach (var c in row.Elements(s + "c"))
                {
                    var sutun = Sutun(c.Attribute("r")?.Value) ?? (hucreler.Count == 0 ? 0 : hucreler.Keys.Max() + 1);
                    var tur = c.Attribute("t")?.Value;
                    var deger = tur switch
                    {
                        "s" => int.TryParse(c.Element(s + "v")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) && i < ortak.Count ? ortak[i] : string.Empty,
                        "inlineStr" => string.Concat(c.Descendants(s + "t").Select(t => t.Value)),
                        _ => c.Element(s + "v")?.Value ?? string.Empty,
                    };
                    hucreler[sutun] = deger;
                }

                if (satirlar.Count > azamiSatir + 1)
                {
                    break;
                }

                var dizi = new string[hucreler.Count == 0 ? 0 : hucreler.Keys.Max() + 1];
                Array.Fill(dizi, string.Empty);
                foreach (var (k, v) in hucreler)
                {
                    dizi[k] = v;
                }

                satirlar.Add(dizi);
            }

            return satirlar;
        }
        catch (Exception e) when (e is InvalidDataException or XmlException)
        {
            throw Gecersiz();
        }
    }

    private static XDocument Yukle(ZipArchiveEntry giris)
    {
        if (giris.Length > 50_000_000)
        {
            throw Gecersiz();
        }

        using var a = giris.Open();
        return XDocument.Load(a);
    }

    private static int? Sutun(string? referans)
    {
        if (string.IsNullOrEmpty(referans))
        {
            return null;
        }

        var n = 0;
        foreach (var ch in referans.TakeWhile(char.IsAsciiLetter))
        {
            n = (n * 26) + (char.ToUpperInvariant(ch) - 'A' + 1);
        }

        return n == 0 ? null : n - 1;
    }

    private static DomainException Gecersiz() => new("Excel dosyası okunamadı. Dosyayı .xlsx olarak yeniden kaydedip deneyin.");
}
