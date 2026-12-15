using System.Security.Cryptography;
using Doruk.Application.Kasa;

namespace Doruk.Infrastructure.Kasa;

/// <summary>
/// YALNIZCA geliştirme ve test: ana anahtar yapılandırmadan (veya geçici olarak bellekten) gelir.
/// Canlı ortamda <see cref="KasaKayitlari"/> bu seçeneği reddeder.
/// </summary>
internal sealed class YerelAnahtarKasasi : IAnahtarKasasi
{
    private const int NonceBoyu = 12;
    private const int EtiketBoyu = 16;
    private readonly byte[] _anahtar;

    public YerelAnahtarKasasi(byte[] anahtar)
    {
        if (anahtar.Length != 32)
        {
            throw new GizliVeriException("Yerel kasa anahtarı 32 bayt (base64) olmalıdır.");
        }

        _anahtar = anahtar;
    }

    public string Tur => "yerel";

    public Task<byte[]> SarAsync(byte[] anahtar, CancellationToken ct)
    {
        var sonuc = new byte[NonceBoyu + anahtar.Length + EtiketBoyu];
        var nonce = sonuc.AsSpan(0, NonceBoyu);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_anahtar, EtiketBoyu);
        aes.Encrypt(nonce, anahtar, sonuc.AsSpan(NonceBoyu, anahtar.Length), sonuc.AsSpan(NonceBoyu + anahtar.Length), "doruk/yerel-kek"u8);
        return Task.FromResult(sonuc);
    }

    public Task<byte[]> AcAsync(byte[] sarili, CancellationToken ct)
    {
        if (sarili.Length <= NonceBoyu + EtiketBoyu)
        {
            throw new GizliVeriException("Sarılı anahtar bozuk.");
        }

        var uzunluk = sarili.Length - NonceBoyu - EtiketBoyu;
        var sonuc = new byte[uzunluk];
        try
        {
            using var aes = new AesGcm(_anahtar, EtiketBoyu);
            aes.Decrypt(sarili.AsSpan(0, NonceBoyu), sarili.AsSpan(NonceBoyu, uzunluk), sarili.AsSpan(NonceBoyu + uzunluk), sonuc, "doruk/yerel-kek"u8);
        }
        catch (CryptographicException e)
        {
            throw new GizliVeriException("Veri anahtarı yerel kasa anahtarıyla açılamadı.", e);
        }

        return Task.FromResult(sonuc);
    }
}
