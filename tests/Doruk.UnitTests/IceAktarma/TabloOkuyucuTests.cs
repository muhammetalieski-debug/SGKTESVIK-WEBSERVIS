using System.IO.Compression;
using System.Text;
using Doruk.Application.IceAktarma;
using Doruk.Domain.Ortak;

namespace Doruk.UnitTests.IceAktarma;

public sealed class TabloOkuyucuTests
{
    [Fact]
    public void CSV_noktali_virgul_tirnak_ve_BOM()
    {
        var metin = "﻿A;B;C\r\n\"x;y\";\"a \"\"b\"\"\";3\r\n;;\r\nson;satir;\n";
        var s = TabloOkuyucu.Oku(new MemoryStream(Encoding.UTF8.GetBytes(metin)), "d.csv");
        Assert.Equal(3, s.Count);
        Assert.Equal(["A", "B", "C"], s[0]);
        Assert.Equal(["x;y", "a \"b\"", "3"], s[1]);
        Assert.Equal(["son", "satir", ""], s[2]);
    }

    [Fact]
    public void CSV_virgul_ayrac()
    {
        var s = TabloOkuyucu.Oku(new MemoryStream(Encoding.UTF8.GetBytes("A,B\n1,2")), "d.csv");
        Assert.Equal(["1", "2"], s[1]);
    }

    [Fact]
    public void XLSX_ortak_metin_satir_ici_metin_ve_bos_hucre()
    {
        var s = TabloOkuyucu.Oku(Xlsx(), "d.xlsx");
        Assert.Equal(["Vergi No", "İşyeri Sicil No", "Ek Kod"], s[0]);
        Assert.Equal(["1234567890", "", "50"], s[1]);
    }

    [Fact]
    public void Bilinmeyen_uzanti_ve_bozuk_xlsx_reddedilir()
    {
        Assert.Throws<DomainException>(() => TabloOkuyucu.Oku(new MemoryStream([1, 2, 3]), "d.pdf"));
        Assert.Throws<DomainException>(() => TabloOkuyucu.Oku(new MemoryStream([1, 2, 3]), "d.xlsx"));
    }

    private static MemoryStream Xlsx()
    {
        var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Yaz(string ad, string icerik)
            {
                using var w = new StreamWriter(z.CreateEntry(ad).Open(), Encoding.UTF8);
                w.Write(icerik);
            }

            const string ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            Yaz("xl/workbook.xml", $"""<workbook xmlns="{ns}" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            Yaz("xl/_rels/workbook.xml.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Target="worksheets/sayfa.xml"/></Relationships>""");
            Yaz("xl/sharedStrings.xml", $"""<sst xmlns="{ns}"><si><t>Vergi No</t></si><si><r><t>İşyeri </t></r><r><t>Sicil No</t></r></si></sst>""");
            Yaz("xl/worksheets/sayfa.xml", $"""<worksheet xmlns="{ns}"><sheetData><row r="1"><c r="A1" t="s"><v>0</v></c><c r="B1" t="s"><v>1</v></c><c r="C1" t="inlineStr"><is><t>Ek Kod</t></is></c></row><row r="2"><c r="A2"><v>1234567890</v></c><c r="C2"><v>50</v></c></row></sheetData></worksheet>""");
        }

        m.Position = 0;
        return m;
    }
}
