using System.Security.Cryptography;
using System.Text;
using Doruk.Application.Kasa;

namespace Doruk.Infrastructure.Kasa;

/// <inheritdoc cref="IGizliVeriKoruyucu"/>
internal sealed class GizliVeriKoruyucu(VeriAnahtariDeposu depo) : IGizliVeriKoruyucu
{
    public async Task<byte[]> SifreleAsync(Guid? tenantId, string baglam, string duzMetin, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(duzMetin);
        var (surum, anahtar) = await depo.AktifAsync(tenantId, ct).ConfigureAwait(false);
        var duz = Encoding.UTF8.GetBytes(duzMetin);
        try
        {
            return GizliVeriBicimi.Sifrele(anahtar, surum, tenantId, baglam, duz);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(duz);
        }
    }

    public async Task<string> CozAsync(Guid? tenantId, string baglam, byte[] sifreli, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sifreli);
        var anahtar = await depo.SurumAsync(tenantId, GizliVeriBicimi.Surum(sifreli), ct).ConfigureAwait(false);
        var duz = GizliVeriBicimi.Coz(anahtar, tenantId, baglam, sifreli);
        try
        {
            return Encoding.UTF8.GetString(duz);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(duz);
        }
    }

    public async Task<string> IndeksAsync(Guid tenantId, string baglam, string deger, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(baglam);
        ArgumentNullException.ThrowIfNull(deger);
        await depo.AktifAsync(tenantId, ct).ConfigureAwait(false); // ilk anahtar yoksa oluşturulur
        var ilk = await depo.SurumAsync(tenantId, 1, ct).ConfigureAwait(false);
        var anahtar = HKDF.DeriveKey(HashAlgorithmName.SHA256, ilk, 32, salt: tenantId.ToByteArray(), info: Encoding.UTF8.GetBytes("doruk-indeks-v1"));
        try
        {
            var veri = Encoding.UTF8.GetBytes(baglam + "\0" + deger);
            return Convert.ToHexStringLower(HMACSHA256.HashData(anahtar, veri));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(anahtar);
        }
    }

    /// <summary>Metin sütunlarında saklanan değerler için: <c>dk1:</c> + base64.</summary>
    public async Task<string> MetinSifreleAsync(Guid? tenantId, string baglam, string duzMetin, CancellationToken ct) =>
        GizliVeriBicimi.MetinOneki + Convert.ToBase64String(await SifreleAsync(tenantId, baglam, duzMetin, ct).ConfigureAwait(false));

    public Task<string> MetinCozAsync(Guid? tenantId, string baglam, string sifreli, CancellationToken ct)
    {
        if (!Sifreli(sifreli))
        {
            throw new GizliVeriException("Değer şifreli biçimde değil.");
        }

        return CozAsync(tenantId, baglam, Convert.FromBase64String(sifreli[GizliVeriBicimi.MetinOneki.Length..]), ct);
    }

    public static bool Sifreli(string? deger) => deger?.StartsWith(GizliVeriBicimi.MetinOneki, StringComparison.Ordinal) == true;
}
