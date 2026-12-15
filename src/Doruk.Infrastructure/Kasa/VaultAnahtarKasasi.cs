using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using Doruk.Application.Kasa;

namespace Doruk.Infrastructure.Kasa;

/// <summary>
/// HashiCorp Vault Transit motoru. Ana anahtar Vault dışına hiç çıkmaz; veri anahtarı Vault'a gönderilip sarılı
/// hâli (<c>vault:vN:...</c>) saklanır. Kimlik doğrulama: AppRole (önerilen) veya doğrudan belirteç.
/// </summary>
internal sealed class VaultAnahtarKasasi(HttpClient http, VaultSecenekleri ayar, TimeProvider saat) : IAnahtarKasasi, IDisposable
{
    private readonly SemaphoreSlim _girisKilidi = new(1, 1);
    private string? _belirtec;
    private DateTimeOffset _belirtecBitis;

    public string Tur => "vault";

    public void Dispose() => _girisKilidi.Dispose();

    public async Task<byte[]> SarAsync(byte[] anahtar, CancellationToken ct)
    {
        var yanit = await GonderAsync("encrypt", new { plaintext = Convert.ToBase64String(anahtar) }, ct).ConfigureAwait(false);
        return Encoding.ASCII.GetBytes(yanit.Ciphertext ?? throw new GizliVeriException("Vault yanıtında şifreli veri yok."));
    }

    public async Task<byte[]> AcAsync(byte[] sarili, CancellationToken ct)
    {
        var yanit = await GonderAsync("decrypt", new { ciphertext = Encoding.ASCII.GetString(sarili) }, ct).ConfigureAwait(false);
        return Convert.FromBase64String(yanit.Plaintext ?? throw new GizliVeriException("Vault yanıtında açık veri yok."));
    }

    public async Task<byte[]> YenidenSarAsync(byte[] sarili, CancellationToken ct)
    {
        var yanit = await GonderAsync("rewrap", new { ciphertext = Encoding.ASCII.GetString(sarili) }, ct).ConfigureAwait(false);
        return Encoding.ASCII.GetBytes(yanit.Ciphertext ?? throw new GizliVeriException("Vault yanıtında şifreli veri yok."));
    }

    private async Task<TransitVeri> GonderAsync(string islem, object govde, CancellationToken ct)
    {
        var belirtec = await BelirtecAsync(ct).ConfigureAwait(false);
        using var istek = new HttpRequestMessage(HttpMethod.Post, $"v1/{ayar.TransitYolu.Trim('/')}/{islem}/{Uri.EscapeDataString(ayar.AnahtarAdi)}")
        {
            Content = JsonContent.Create(govde),
        };
        Basliklar(istek, belirtec);
        using var yanit = await GonderGuvenliAsync(istek, ct).ConfigureAwait(false);
        if (!yanit.IsSuccessStatusCode)
        {
            // Yanıt gövdesi loglanmaz ve iletilmez; yalnızca durum kodu.
            throw new GizliVeriException($"Anahtar kasası (Vault) isteği başarısız: HTTP {(int)yanit.StatusCode} ({islem}).");
        }

        var sonuc = await yanit.Content.ReadFromJsonAsync<VaultYaniti<TransitVeri>>(ct).ConfigureAwait(false);
        return sonuc?.Data ?? throw new GizliVeriException("Vault yanıtı okunamadı.");
    }

    private async Task<string> BelirtecAsync(CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(ayar.Token))
        {
            return ayar.Token;
        }

        if (_belirtec is not null && saat.GetUtcNow() < _belirtecBitis)
        {
            return _belirtec;
        }

        await _girisKilidi.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_belirtec is not null && saat.GetUtcNow() < _belirtecBitis)
            {
                return _belirtec;
            }

            if (string.IsNullOrWhiteSpace(ayar.RoleId) || string.IsNullOrWhiteSpace(ayar.SecretId))
            {
                throw new GizliVeriException("Vault için Token veya AppRole (RoleId + SecretId) yapılandırılmalıdır.");
            }

            using var istek = new HttpRequestMessage(HttpMethod.Post, $"v1/auth/{ayar.AppRoleYolu.Trim('/')}/login")
            {
                Content = JsonContent.Create(new { role_id = ayar.RoleId, secret_id = ayar.SecretId }),
            };
            Basliklar(istek, null);
            using var yanit = await GonderGuvenliAsync(istek, ct).ConfigureAwait(false);
            if (!yanit.IsSuccessStatusCode)
            {
                throw new GizliVeriException($"Vault AppRole girişi başarısız: HTTP {(int)yanit.StatusCode}.");
            }

            var giris = await yanit.Content.ReadFromJsonAsync<VaultYaniti<object>>(ct).ConfigureAwait(false);
            var auth = giris?.Auth ?? throw new GizliVeriException("Vault giriş yanıtı okunamadı.");
            _belirtec = auth.ClientToken;
            // Süre dolmadan yenile: kira süresinin %80'i.
            _belirtecBitis = saat.GetUtcNow().AddSeconds(Math.Max(30, auth.LeaseDuration * 0.8));
            return _belirtec ?? throw new GizliVeriException("Vault giriş yanıtında belirteç yok.");
        }
        finally
        {
            _girisKilidi.Release();
        }
    }

    private async Task<HttpResponseMessage> GonderGuvenliAsync(HttpRequestMessage istek, CancellationToken ct)
    {
        try
        {
            return await http.SendAsync(istek, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            throw new GizliVeriException("Anahtar kasasına (Vault) bağlanılamadı.", e);
        }
    }

    private void Basliklar(HttpRequestMessage istek, string? belirtec)
    {
        if (belirtec is not null)
        {
            istek.Headers.Add("X-Vault-Token", belirtec);
        }

        if (!string.IsNullOrWhiteSpace(ayar.AdAlani))
        {
            istek.Headers.Add("X-Vault-Namespace", ayar.AdAlani);
        }
    }

    private sealed record VaultYaniti<T>(
        [property: JsonPropertyName("data")] T? Data,
        [property: JsonPropertyName("auth")] VaultAuth? Auth);

    private sealed record VaultAuth(
        [property: JsonPropertyName("client_token")] string? ClientToken,
        [property: JsonPropertyName("lease_duration")] int LeaseDuration);

    private sealed record TransitVeri(
        [property: JsonPropertyName("ciphertext")] string? Ciphertext,
        [property: JsonPropertyName("plaintext")] string? Plaintext);
}
