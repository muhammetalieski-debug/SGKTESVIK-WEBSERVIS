namespace Doruk.Application.Kasa;

/// <summary>
/// Gizli veriyi (SGK şifreleri, TC kimlik numarası, TOTP anahtarları) firma veri anahtarıyla şifreler.
/// <para>
/// Şifreli değer, <c>tenantId</c> ve <c>baglam</c> ile bağlıdır (AES-GCM ek doğrulama verisi):
/// başka bir firmaya, kayda veya alana kopyalanan değer çözülemez.
/// </para>
/// <c>tenantId</c> boşsa sistem anahtarı kullanılır (kiracısız kullanıcılar, oturum anahtarları).
/// </summary>
public interface IGizliVeriKoruyucu
{
    Task<byte[]> SifreleAsync(Guid? tenantId, string baglam, string duzMetin, CancellationToken ct);

    Task<string> CozAsync(Guid? tenantId, string baglam, byte[] sifreli, CancellationToken ct);

    /// <summary>
    /// Eşleştirme için tek yönlü, deterministik indeks (HMAC-SHA256, 64 hex karakter). Anahtar, firmanın ilk veri
    /// anahtarından türetilir; anahtar yenilemede değişmez. Değerin kendisi indeksten geri elde edilemez.
    /// </summary>
    Task<string> IndeksAsync(Guid tenantId, string baglam, string deger, CancellationToken ct);
}

/// <summary>Şifreli veri çözülemedi (yanlış bağlam, bozulmuş veri veya erişilemeyen anahtar). Mesaj veri içermez.</summary>
public sealed class GizliVeriException : Exception
{
    public GizliVeriException(string message) : base(message) { }

    public GizliVeriException(string message, Exception innerException) : base(message, innerException) { }

    public GizliVeriException() { }
}
