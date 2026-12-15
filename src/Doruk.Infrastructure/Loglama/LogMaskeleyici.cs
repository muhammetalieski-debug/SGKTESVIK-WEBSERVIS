using System.Globalization;
using System.Text.RegularExpressions;

namespace Doruk.Infrastructure.Loglama;

/// <summary>
/// Log ve SGK çağrı kayıtlarına girebilecek hassas verileri maskeler. İki katman vardır:
/// <list type="number">
/// <item>Alan adı: adı şifre, parola, belirteç, TC kimlik numarası, kullanıcı adı vb. olan değerin tamamı gizlenir.</item>
/// <item>İçerik: metnin içinde geçen 11 haneli TC kimlik numarası biçimindeki sayılar, <c>Password=…</c> gibi
/// anahtar=değer çiftleri, Bearer/Vault belirteçleri, şifreli veri blokları ve XML'deki şifre/kimlik öğeleri.</item>
/// </list>
/// Maskeleme bilerek fazla temkinlidir: 11 haneli ve 0 ile başlamayan her sayı gizlenir.
/// </summary>
public static partial class LogMaskeleyici
{
    public const string Maske = "***";

    private static readonly string[] HassasParcalar =
    [
        "sifre", "parola", "password", "passwd", "pwd", "secret", "token", "tckn", "tckimlik", "tcno",
        "kimlikno", "kullaniciadi", "username", "apikey", "authorization", "cookie", "connectionstring",
    ];

    /// <summary>Alan (özellik, JSON anahtarı, XML öğesi) adı hassas mı? Büyük/küçük harf ve Türkçe karakter duyarsızdır.</summary>
    public static bool HassasAlan(string? ad)
    {
        if (string.IsNullOrEmpty(ad))
        {
            return false;
        }

        var n = Normalize(ad);
        return n is "tc" or "tckn" || HassasParcalar.Any(p => n.Contains(p, StringComparison.Ordinal));
    }

    /// <summary>Metindeki hassas içerikleri maskeler. Boş veya null girişi aynen döner.</summary>
    public static string? Maskele(string? metin)
    {
        if (string.IsNullOrEmpty(metin))
        {
            return metin;
        }

        var s = XmlOgesi().Replace(metin, m => $"<{m.Groups["ad"].Value}>{Maske}</{m.Groups["ad"].Value}>");
        s = AnahtarDeger().Replace(s, m => m.Groups["ad"].Value + m.Groups["ayrac"].Value + Maske);
        s = Bearer().Replace(s, "Bearer " + Maske);
        s = VaultBelirteci().Replace(s, "hvs." + Maske);
        s = VaultSifreli().Replace(s, m => m.Groups["on"].Value + Maske);
        s = DorukSifreli().Replace(s, "dk1:" + Maske);
        s = TcKimlik().Replace(s, "[TC]");
        return s;
    }

    private static string Normalize(string ad)
    {
        Span<char> buf = ad.Length <= 128 ? stackalloc char[ad.Length] : new char[ad.Length];
        var n = 0;
        foreach (var c in ad)
        {
            var k = c switch
            {
                'ş' or 'Ş' => 's',
                'ı' or 'I' or 'İ' => 'i',
                'ğ' or 'Ğ' => 'g',
                'ü' or 'Ü' => 'u',
                'ö' or 'Ö' => 'o',
                'ç' or 'Ç' => 'c',
                _ => char.ToLower(c, CultureInfo.InvariantCulture),
            };
            if (char.IsAsciiLetterOrDigit(k))
            {
                buf[n++] = k;
            }
        }

        return new string(buf[..n]);
    }

    // 11 haneli, 0 ile başlamayan, harf/rakamla bitişik olmayan sayılar (TC kimlik numarası biçimi).
    [GeneratedRegex(@"(?<![0-9A-Za-z])[1-9][0-9]{10}(?![0-9A-Za-z])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex TcKimlik();

    // Password=..., "parola":"...", \"sifre\":\"...\" (JSON içinde kaçışlı), token: ...
    [GeneratedRegex(
        @"(?<![A-Za-z])(?<ad>pass(?:word|wd)?|parola|[sş]ifre|pwd|secret(?:_?id)?|client_?secret|token|api[_-]?key|tckn|tc_?kimlik_?no|x-vault-token)(?<ayrac>\\?""?\s*[=:]\s*\\?""?)(?<deger>[^\s;,&""\\}<]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 200)]
    private static partial Regex AnahtarDeger();

    [GeneratedRegex(@"(?i)\bbearer\s+[A-Za-z0-9._~+/=-]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Bearer();

    [GeneratedRegex(@"\bhv[sbr]\.[A-Za-z0-9_-]{8,}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex VaultBelirteci();

    [GeneratedRegex(@"(?<on>\bvault:v[0-9]+:)[A-Za-z0-9+/=]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex VaultSifreli();

    [GeneratedRegex(@"\bdk1:[A-Za-z0-9+/=_-]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex DorukSifreli();

    // <sifre>..</sifre>, <ns:isyeriSifre>..</ns:isyeriSifre>, <tcKimlikNo>..</tcKimlikNo>, <kullaniciAdi>..</kullaniciAdi>,
    // <wsToken>..</wsToken> (Vizite oturum anahtarı)
    [GeneratedRegex(
        @"<(?<ad>(?:[A-Za-z_][\w.-]*:)?[\w.-]*(?:[sS]ifre|[pP]arola|[pP]assword|[tT][cC][kK]imlik[nN]o|[tT][cC][nN]o|[tT][cC][kK][nN]|[kK]ullanici[aA]di|[uU]ser[nN]ame|[tT]oken)[\w.-]*)(?:\s[^>]*)?>[^<]*</\k<ad>>",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 200)]
    private static partial Regex XmlOgesi();
}
