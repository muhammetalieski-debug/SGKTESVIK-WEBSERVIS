using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Doruk.Application.IceAktarma;

/// <summary>
/// Bağımlılıksız, akış hâlinde Excel (xlsx) yazıcı. Sayfalar sırayla yazılır; bellekte tablo tutulmaz, bu yüzden
/// milyonlarca satır yazılabilir. Bir sayfa en fazla <see cref="AzamiSatir"/> veri satırı alır (Excel sınırı).
/// </summary>
public sealed class XlsxYazici : IDisposable
{
    /// <summary>Excel'in sayfa sınırı 1.048.576 satır; başlık satırı düşülür.</summary>
    public const int AzamiSatir = 1_048_575;

    private const string Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XmlWriterSettings Ayar = new() { Encoding = new UTF8Encoding(false), CloseOutput = false };

    private readonly ZipArchive _zip;
    private readonly List<string> _sayfalar = [];
    private XmlWriter? _xml;
    private Stream? _akis;
    private int _satir;
    private bool _bitti;

    public XlsxYazici(Stream cikti) => _zip = new ZipArchive(cikti, ZipArchiveMode.Create, leaveOpen: true);

    /// <summary>Hücre biçimi: metin, tam sayı, para (2 ondalık), kalın başlık.</summary>
    public enum Bicim
    {
        Metin = 0,
        Baslik = 1,
        Para = 2,
        Tamsayi = 3,
    }

    /// <summary>Yeni sayfa açar ve başlık satırını yazar. Önceki sayfa kapatılır.</summary>
    public void SayfaAc(string ad, IReadOnlyList<string> basliklar, IReadOnlyList<double>? genislikler = null)
    {
        ArgumentNullException.ThrowIfNull(basliklar);
        SayfaKapat();
        _sayfalar.Add(SayfaAdi(ad));
        _akis = _zip.CreateEntry($"xl/worksheets/sheet{_sayfalar.Count}.xml", CompressionLevel.Fastest).Open();
        _xml = XmlWriter.Create(_akis, Ayar);
        _xml.WriteStartDocument();
        _xml.WriteStartElement("worksheet", Ns);
        _xml.WriteStartElement("sheetViews");
        _xml.WriteStartElement("sheetView");
        _xml.WriteAttributeString("workbookViewId", "0");
        _xml.WriteStartElement("pane");
        _xml.WriteAttributeString("ySplit", "1");
        _xml.WriteAttributeString("topLeftCell", "A2");
        _xml.WriteAttributeString("activePane", "bottomLeft");
        _xml.WriteAttributeString("state", "frozen");
        _xml.WriteEndElement();
        _xml.WriteEndElement();
        _xml.WriteEndElement();
        if (genislikler is { Count: > 0 })
        {
            _xml.WriteStartElement("cols");
            for (var i = 0; i < genislikler.Count; i++)
            {
                _xml.WriteStartElement("col");
                _xml.WriteAttributeString("min", (i + 1).ToString(CultureInfo.InvariantCulture));
                _xml.WriteAttributeString("max", (i + 1).ToString(CultureInfo.InvariantCulture));
                _xml.WriteAttributeString("width", genislikler[i].ToString(CultureInfo.InvariantCulture));
                _xml.WriteAttributeString("customWidth", "1");
                _xml.WriteEndElement();
            }

            _xml.WriteEndElement();
        }

        _xml.WriteStartElement("sheetData");
        _satir = 0;
        SatirBaslat();
        foreach (var b in basliklar)
        {
            Metin(b, Bicim.Baslik);
        }

        SatirBitir();
    }

    /// <summary>Açık sayfaya yazılan veri satırı sayısı (başlık hariç).</summary>
    public int VeriSatiri => Math.Max(0, _satir - 1);

    public void SatirBaslat()
    {
        var x = _xml ?? throw new InvalidOperationException("Önce sayfa açılmalı.");
        _satir++;
        x.WriteStartElement("row");
        x.WriteAttributeString("r", _satir.ToString(CultureInfo.InvariantCulture));
    }

    public void SatirBitir() => _xml!.WriteEndElement();

    public void Metin(string? deger, Bicim bicim = Bicim.Metin)
    {
        var x = _xml!;
        x.WriteStartElement("c");
        x.WriteAttributeString("t", "inlineStr");
        if (bicim != Bicim.Metin)
        {
            x.WriteAttributeString("s", ((int)bicim).ToString(CultureInfo.InvariantCulture));
        }

        x.WriteStartElement("is");
        x.WriteStartElement("t");
        x.WriteAttributeString("xml", "space", null, "preserve");
        x.WriteString(Temizle(deger ?? string.Empty));
        x.WriteEndElement();
        x.WriteEndElement();
        x.WriteEndElement();
    }

    public void Sayi(decimal? deger, Bicim bicim = Bicim.Para)
    {
        if (deger is null)
        {
            Metin(string.Empty);
            return;
        }

        var x = _xml!;
        x.WriteStartElement("c");
        x.WriteAttributeString("s", ((int)bicim).ToString(CultureInfo.InvariantCulture));
        x.WriteElementString("v", deger.Value.ToString(CultureInfo.InvariantCulture));
        x.WriteEndElement();
    }

    /// <summary>Sayfaları, stilleri ve çalışma kitabını yazıp arşivi kapatır.</summary>
    public void Bitir()
    {
        if (_bitti)
        {
            return;
        }

        SayfaKapat();
        if (_sayfalar.Count == 0)
        {
            SayfaAc("Sayfa1", []);
            SayfaKapat();
        }

        Yaz("[Content_Types].xml", x =>
        {
            const string ct = "http://schemas.openxmlformats.org/package/2006/content-types";
            x.WriteStartElement("Types", ct);
            Varsayilan(x, ct, "rels", "application/vnd.openxmlformats-package.relationships+xml");
            Varsayilan(x, ct, "xml", "application/xml");
            Gecersiz(x, ct, "/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
            Gecersiz(x, ct, "/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
            for (var i = 1; i <= _sayfalar.Count; i++)
            {
                Gecersiz(x, ct, $"/xl/worksheets/sheet{i}.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
            }

            x.WriteEndElement();
        });
        Yaz("_rels/.rels", x => Iliskiler(x, [("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "xl/workbook.xml")]));
        Yaz("xl/_rels/workbook.xml.rels", x => Iliskiler(x,
        [
            .. _sayfalar.Select((_, i) => ($"rId{i + 1}", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet", $"worksheets/sheet{i + 1}.xml")),
            ($"rId{_sayfalar.Count + 1}", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles", "styles.xml"),
        ]));
        Yaz("xl/workbook.xml", x =>
        {
            x.WriteStartElement("workbook", Ns);
            x.WriteAttributeString("xmlns", "r", null, "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
            x.WriteStartElement("sheets");
            for (var i = 0; i < _sayfalar.Count; i++)
            {
                x.WriteStartElement("sheet");
                x.WriteAttributeString("name", _sayfalar[i]);
                x.WriteAttributeString("sheetId", (i + 1).ToString(CultureInfo.InvariantCulture));
                x.WriteAttributeString("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships", $"rId{i + 1}");
                x.WriteEndElement();
            }

            x.WriteEndElement();
            x.WriteEndElement();
        });
        Yaz("xl/styles.xml", Stiller);
        _bitti = true;
        _zip.Dispose();
    }

    public void Dispose()
    {
        _xml?.Dispose();
        _akis?.Dispose();
        _zip.Dispose();
    }

    private void SayfaKapat()
    {
        if (_xml is null)
        {
            return;
        }

        _xml.WriteEndElement(); // sheetData
        _xml.WriteEndElement(); // worksheet
        _xml.WriteEndDocument();
        _xml.Dispose();
        _akis!.Dispose();
        _xml = null;
        _akis = null;
    }

    private string SayfaAdi(string ad)
    {
        // Excel: en fazla 31 karakter, : \ / ? * [ ] yasak, adlar benzersiz.
        var temiz = new string([.. ad.Where(c => c is not (':' or '\\' or '/' or '?' or '*' or '[' or ']'))]);
        temiz = temiz.Length > 31 ? temiz[..31] : temiz;
        var aday = temiz.Length == 0 ? "Sayfa" : temiz;
        for (var n = 2; _sayfalar.Contains(aday, StringComparer.OrdinalIgnoreCase); n++)
        {
            var ek = $" {n}";
            aday = (temiz.Length + ek.Length > 31 ? temiz[..(31 - ek.Length)] : temiz) + ek;
        }

        return aday;
    }

    /// <summary>XML 1.0'da geçersiz denetim karakterlerini çıkarır.</summary>
    private static string Temizle(string s) =>
        s.Any(c => c < 0x20 && c is not ('\t' or '\n' or '\r')) ? new string([.. s.Where(c => c >= 0x20 || c is '\t' or '\n' or '\r')]) : s;

    private void Yaz(string ad, Action<XmlWriter> govde)
    {
        using var akis = _zip.CreateEntry(ad, CompressionLevel.Fastest).Open();
        using var x = XmlWriter.Create(akis, Ayar);
        x.WriteStartDocument();
        govde(x);
        x.WriteEndDocument();
    }

    private static void Varsayilan(XmlWriter x, string ns, string uzanti, string tur)
    {
        x.WriteStartElement("Default", ns);
        x.WriteAttributeString("Extension", uzanti);
        x.WriteAttributeString("ContentType", tur);
        x.WriteEndElement();
    }

    private static void Gecersiz(XmlWriter x, string ns, string parca, string tur)
    {
        x.WriteStartElement("Override", ns);
        x.WriteAttributeString("PartName", parca);
        x.WriteAttributeString("ContentType", tur);
        x.WriteEndElement();
    }

    private static void Iliskiler(XmlWriter x, IEnumerable<(string Id, string Tur, string Hedef)> iliskiler)
    {
        const string ns = "http://schemas.openxmlformats.org/package/2006/relationships";
        x.WriteStartElement("Relationships", ns);
        foreach (var (id, tur, hedef) in iliskiler)
        {
            x.WriteStartElement("Relationship", ns);
            x.WriteAttributeString("Id", id);
            x.WriteAttributeString("Type", tur);
            x.WriteAttributeString("Target", hedef);
            x.WriteEndElement();
        }

        x.WriteEndElement();
    }

    private static void Stiller(XmlWriter x)
    {
        x.WriteStartElement("styleSheet", Ns);
        x.WriteStartElement("numFmts");
        x.WriteAttributeString("count", "1");
        x.WriteStartElement("numFmt");
        x.WriteAttributeString("numFmtId", "164");
        x.WriteAttributeString("formatCode", "#,##0.00");
        x.WriteEndElement();
        x.WriteEndElement();

        x.WriteStartElement("fonts");
        x.WriteAttributeString("count", "2");
        x.WriteStartElement("font");
        x.WriteStartElement("sz");
        x.WriteAttributeString("val", "11");
        x.WriteEndElement();
        x.WriteStartElement("name");
        x.WriteAttributeString("val", "Calibri");
        x.WriteEndElement();
        x.WriteEndElement();
        x.WriteStartElement("font");
        x.WriteElementString("b", string.Empty);
        x.WriteStartElement("sz");
        x.WriteAttributeString("val", "11");
        x.WriteEndElement();
        x.WriteStartElement("name");
        x.WriteAttributeString("val", "Calibri");
        x.WriteEndElement();
        x.WriteEndElement();
        x.WriteEndElement();

        x.WriteStartElement("fills");
        x.WriteAttributeString("count", "2");
        foreach (var desen in new[] { "none", "gray125" })
        {
            x.WriteStartElement("fill");
            x.WriteStartElement("patternFill");
            x.WriteAttributeString("patternType", desen);
            x.WriteEndElement();
            x.WriteEndElement();
        }

        x.WriteEndElement();
        x.WriteStartElement("borders");
        x.WriteAttributeString("count", "1");
        x.WriteElementString("border", string.Empty);
        x.WriteEndElement();
        x.WriteStartElement("cellStyleXfs");
        x.WriteAttributeString("count", "1");
        x.WriteStartElement("xf");
        x.WriteAttributeString("numFmtId", "0");
        x.WriteEndElement();
        x.WriteEndElement();

        // Sıra Bicim enum'uyla aynı: 0 metin, 1 kalın başlık, 2 para, 3 tam sayı.
        x.WriteStartElement("cellXfs");
        x.WriteAttributeString("count", "4");
        foreach (var (fmt, font) in new[] { ("0", "0"), ("0", "1"), ("164", "0"), ("3", "0") })
        {
            x.WriteStartElement("xf");
            x.WriteAttributeString("numFmtId", fmt);
            x.WriteAttributeString("fontId", font);
            x.WriteAttributeString("xfId", "0");
            if (fmt != "0")
            {
                x.WriteAttributeString("applyNumberFormat", "1");
            }

            if (font != "0")
            {
                x.WriteAttributeString("applyFont", "1");
            }

            x.WriteEndElement();
        }

        x.WriteEndElement();
        x.WriteStartElement("cellStyles");
        x.WriteAttributeString("count", "1");
        x.WriteStartElement("cellStyle");
        x.WriteAttributeString("name", "Normal");
        x.WriteAttributeString("xfId", "0");
        x.WriteAttributeString("builtinId", "0");
        x.WriteEndElement();
        x.WriteEndElement();
        x.WriteEndElement();
    }
}
