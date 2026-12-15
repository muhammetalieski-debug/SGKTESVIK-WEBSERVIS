namespace Doruk.Infrastructure.Kasa;

/// <summary>
/// Ana anahtar (KEK) sağlayıcısı. Ana anahtar uygulamaya hiç gelmez (Vault) veya işletim sistemi tarafından
/// korunur (DPAPI); uygulama yalnızca firma veri anahtarlarını sarmak ve açmak için kullanır.
/// </summary>
public interface IAnahtarKasasi
{
    /// <summary>Veri anahtarı kaydına yazılan kasa türü (<c>dpapi</c>, <c>vault</c>, <c>yerel</c>).</summary>
    string Tur { get; }

    Task<byte[]> SarAsync(byte[] anahtar, CancellationToken ct);

    Task<byte[]> AcAsync(byte[] sarili, CancellationToken ct);

    /// <summary>Sarılı anahtarı kasanın güncel ana anahtar sürümüyle yeniden sarar.</summary>
    async Task<byte[]> YenidenSarAsync(byte[] sarili, CancellationToken ct)
    {
        var acik = await AcAsync(sarili, ct).ConfigureAwait(false);
        try
        {
            return await SarAsync(acik, ct).ConfigureAwait(false);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(acik);
        }
    }
}

/// <summary>Kasa yapılandırılmadığında kullanılır; her çağrıda anlaşılır bir hata verir.</summary>
internal sealed class YapilandirilmamisKasa : IAnahtarKasasi
{
    public string Tur => "yok";

    public Task<byte[]> SarAsync(byte[] anahtar, CancellationToken ct) => throw Hata();

    public Task<byte[]> AcAsync(byte[] sarili, CancellationToken ct) => throw Hata();

    private static Application.Kasa.GizliVeriException Hata() =>
        new("Anahtar kasası yapılandırılmadı (Kasa:Saglayici = Dpapi, Vault veya geliştirmede Yerel).");
}
