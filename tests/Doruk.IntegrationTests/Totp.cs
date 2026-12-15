using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

namespace Doruk.IntegrationTests;

/// <summary>Testlerde kimlik doğrulayıcı uygulamasının yerine RFC 6238 TOTP kodu üretir.</summary>
internal static class Totp
{
    public static string Kod(string base32Anahtar, DateTimeOffset? zaman = null)
    {
        var anahtar = Base32Coz(base32Anahtar);
        var adim = (zaman ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() / 30;
        Span<byte> sayac = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(sayac, adim);
#pragma warning disable CA5350 // RFC 6238 varsayılanı HMAC-SHA1; yalnızca test kodu üretimi.
        var hash = HMACSHA1.HashData(anahtar, sayac);
#pragma warning restore CA5350
        var ofset = hash[^1] & 0x0F;
        var ikili = (BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(ofset)) & 0x7FFFFFFF) % 1_000_000;
        return ikili.ToString("D6", CultureInfo.InvariantCulture);
    }

    private static byte[] Base32Coz(string metin)
    {
        const string Alfabe = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var temiz = metin.Trim().TrimEnd('=').ToUpperInvariant();
        var cikti = new List<byte>();
        int tampon = 0, bit = 0;
        foreach (var c in temiz)
        {
            tampon = (tampon << 5) | Alfabe.IndexOf(c, StringComparison.Ordinal);
            bit += 5;
            if (bit >= 8)
            {
                cikti.Add((byte)(tampon >> (bit - 8)));
                bit -= 8;
            }
        }

        return [.. cikti];
    }
}
