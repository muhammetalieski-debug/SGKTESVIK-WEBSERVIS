using System.Diagnostics.CodeAnalysis;
using Doruk.Domain.Ortak;

namespace Doruk.Domain.Isyerleri;

/// <summary>
/// 26 haneli SGK işyeri sicil numarası.
/// <para>
/// Hane yapısı: mahiyet (1) + iş kolu (4) + yeni ünite (2) + eski ünite (2) + sıra no (7) + il (3) + ilçe (2)
/// + kontrol (2) + alt işveren / aracı no (3) = 26.
/// </para>
/// <para>
/// DOĞRULANMADI: mahiyet, iş kolu, ünite, sıra no, ilçe ve kontrol hanelerinin uzunlukları ikincil kaynakla
/// (muhasebenews.com) teyit edildi; eski ünite (2) ve il kodunun 3 hane olması muhtasar aktarım dosyasındaki
/// sütunlarla (İl Kodu "006") tutarlı ama resmî SGK kaynağıyla doğrulanmadı. Kontrol numarasının hesaplama
/// algoritması bilinmediği için kontrol haneleri DENETLENMEZ.
/// </para>
/// </summary>
public sealed record SicilNo
{
    public const int Uzunluk = 26;

    private SicilNo(string deger) => Deger = deger;

    /// <summary>Boşluk ve ayırıcı içermeyen 26 hane.</summary>
    public string Deger { get; }

    public string Mahiyet => Deger[..1];
    public string IsKolu => Deger[1..5];
    public string YeniUnite => Deger[5..7];
    public string EskiUnite => Deger[7..9];
    public string SiraNo => Deger[9..16];
    public string IlKodu => Deger[16..19];
    public string IlceKodu => Deger[19..21];
    public string KontrolNo => Deger[21..23];
    public string AltIsverenNo => Deger[23..26];

    /// <summary>Alt işveren (aracı) numarası "000" değilse işyeri alt işveren (taşeron) işyeridir.</summary>
    public bool AltIsverenMi => AltIsverenNo != "000";

    /// <summary>
    /// Muhtasar aktarım dosyasındaki işyeri anahtarı:
    /// Yeni Ünite + Eski Ünite + İşyeri Sıra No + İl Kodu + Alt İşveren No.
    /// </summary>
    public string MuhtasarAnahtari => YeniUnite + EskiUnite + SiraNo + IlKodu + AltIsverenNo;

    /// <summary>Okunabilir biçim: <c>2 1234 01 01 1234567 006 01 23 000</c>.</summary>
    public string Bicimli =>
        $"{Mahiyet} {IsKolu} {YeniUnite} {EskiUnite} {SiraNo} {IlKodu} {IlceKodu} {KontrolNo} {AltIsverenNo}";

    public static SicilNo Parse(string? metin) =>
        TryParse(metin, out var sicil, out var hata) ? sicil : throw new DomainException(hata);

    public static bool TryParse(string? metin, [NotNullWhen(true)] out SicilNo? sicil, [NotNullWhen(false)] out string? hata)
    {
        sicil = null;
        var rakamlar = Metin.SadeceRakam(metin);

        if (rakamlar.Length == 0)
        {
            hata = "Sicil numarası boş olamaz.";
            return false;
        }

        if (!rakamlar.All(char.IsAsciiDigit))
        {
            hata = "Sicil numarası yalnızca rakamlardan oluşmalıdır.";
            return false;
        }

        if (rakamlar.Length != Uzunluk)
        {
            hata = $"Sicil numarası {Uzunluk} haneli olmalıdır (girilen: {rakamlar.Length} hane).";
            return false;
        }

        if (rakamlar[16..19] == "000")
        {
            hata = "Sicil numarasındaki il kodu 000 olamaz.";
            return false;
        }

        if (rakamlar[9..16] == "0000000")
        {
            hata = "Sicil numarasındaki işyeri sıra numarası 0000000 olamaz.";
            return false;
        }

        sicil = new SicilNo(rakamlar);
        hata = null;
        return true;
    }

    public override string ToString() => Deger;
}
