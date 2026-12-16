using System.Globalization;
using System.Text;

namespace Doruk.IntegrationTests.Tesvik;

/// <summary>
/// Sentetik APHB üretici. TC kimlik numaraları algoritmaya uygun ama rastgeledir ve "9" ile başlar; ad soyad
/// "Sentetik" önekiyle üretilir. Gerçek kişi verisi içermez.
/// </summary>
internal static class SentetikAphb
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public const string Baslik = "İşyeri Sicil No;Dönem;TC Kimlik No;Ad;Soyad;Belge Türü;Kanun No;Prim Günü;PEK;İşe Giriş;Doğum Tarihi;Cinsiyet;Engelli;Önceki 6 Ay İşsiz;İŞKUR Kayıtlı;Mesleki Belge";

    public static string Tc(Random r)
    {
        var d = new int[11];
        d[0] = 9;
        for (var i = 1; i < 9; i++)
        {
            d[i] = r.Next(10);
        }

        var tek = d[0] + d[2] + d[4] + d[6] + d[8];
        var cift = d[1] + d[3] + d[5] + d[7];
        d[9] = (((tek * 7) - cift) % 10 + 10) % 10;
        d[10] = d.Take(10).Sum() % 10;
        return string.Concat(d);
    }

    public sealed record Kisi(string Tc, string Ad, DateOnly IseGiris, DateOnly Dogum, string Cinsiyet, bool Engelli, bool Issiz, string Kanun, decimal Pek);

    /// <summary>Bir işyeri için ilk ve son ay arasındaki dönemlerin satırlarını yazar.</summary>
    public static void Yaz(StringBuilder sb, string sicil, IEnumerable<Kisi> kisiler, int yil, int ilkAy, int sonAy)
    {
        foreach (var k in kisiler)
        {
            for (var ay = ilkAy; ay <= sonAy; ay++)
            {
                if (new DateOnly(yil, ay, 1).AddMonths(1) <= k.IseGiris)
                {
                    continue; // henüz işe girmemiş
                }

                sb.Append(sicil).Append(';')
                    .Append(yil.ToString("0000", Tr)).Append('/').Append(ay.ToString("00", Tr)).Append(';')
                    .Append(k.Tc).Append(';')
                    .Append(k.Ad).Append(";Sentetik;1;")
                    .Append(k.Kanun).Append(";30;")
                    .Append(k.Pek.ToString("N2", Tr)).Append(';')
                    .Append(k.IseGiris.ToString("dd.MM.yyyy", Tr)).Append(';')
                    .Append(k.Dogum.ToString("dd.MM.yyyy", Tr)).Append(';')
                    .Append(k.Cinsiyet).Append(';')
                    .Append(k.Engelli ? "Evet" : "Hayır").Append(';')
                    .Append(k.Issiz ? "Evet" : "Hayır").Append(';')
                    .Append("Hayır;Yok")
                    .AppendLine();
            }
        }
    }
}
