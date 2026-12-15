using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Doruk.Application.Kasa;

namespace Doruk.Infrastructure.Kasa;

/// <summary>
/// Şifreli değerin bayt düzeni: <c>[1: biçim=1][4: anahtar sürümü, big-endian][12: nonce][n: şifreli][16: etiket]</c>.
/// AES-256-GCM; ek doğrulama verisi <c>doruk/v1/{firma veya "sistem"}/{bağlam}</c>.
/// </summary>
internal static class GizliVeriBicimi
{
    public const byte Bicim = 1;
    public const int AnahtarBoyu = 32;
    private const int BaslikBoyu = 1 + 4;
    private const int NonceBoyu = 12;
    private const int EtiketBoyu = 16;

    /// <summary>Metin olarak saklanan değerlerin (ör. kullanıcı belirteçleri) öneki.</summary>
    public const string MetinOneki = "dk1:";

    public static byte[] Sifrele(byte[] anahtar, int surum, Guid? tenantId, string baglam, ReadOnlySpan<byte> duz)
    {
        var sonuc = new byte[BaslikBoyu + NonceBoyu + duz.Length + EtiketBoyu];
        sonuc[0] = Bicim;
        BinaryPrimitives.WriteInt32BigEndian(sonuc.AsSpan(1, 4), surum);
        var nonce = sonuc.AsSpan(BaslikBoyu, NonceBoyu);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(anahtar, EtiketBoyu);
        aes.Encrypt(nonce, duz, sonuc.AsSpan(BaslikBoyu + NonceBoyu, duz.Length), sonuc.AsSpan(sonuc.Length - EtiketBoyu), Ek(tenantId, baglam));
        return sonuc;
    }

    public static int Surum(byte[] sifreli)
    {
        if (sifreli.Length < BaslikBoyu + NonceBoyu + EtiketBoyu || sifreli[0] != Bicim)
        {
            throw new GizliVeriException("Şifreli veri tanınmayan biçimde.");
        }

        return BinaryPrimitives.ReadInt32BigEndian(sifreli.AsSpan(1, 4));
    }

    public static byte[] Coz(byte[] anahtar, Guid? tenantId, string baglam, byte[] sifreli)
    {
        Surum(sifreli);
        var uzunluk = sifreli.Length - BaslikBoyu - NonceBoyu - EtiketBoyu;
        var duz = new byte[uzunluk];
        try
        {
            using var aes = new AesGcm(anahtar, EtiketBoyu);
            aes.Decrypt(sifreli.AsSpan(BaslikBoyu, NonceBoyu), sifreli.AsSpan(BaslikBoyu + NonceBoyu, uzunluk),
                sifreli.AsSpan(sifreli.Length - EtiketBoyu), duz, Ek(tenantId, baglam));
        }
        catch (CryptographicException e)
        {
            // Değiştirilmiş veri, yanlış firma/bağlam veya yanlış anahtar.
            throw new GizliVeriException("Şifreli veri doğrulanamadı (bozulmuş veya başka bir kayda ait).", e);
        }

        return duz;
    }

    private static byte[] Ek(Guid? tenantId, string baglam) =>
        Encoding.UTF8.GetBytes($"doruk/v1/{(tenantId is { } t ? t.ToString("N") : "sistem")}/{baglam}");
}
