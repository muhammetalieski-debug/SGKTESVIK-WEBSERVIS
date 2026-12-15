using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Doruk.Application.Kasa;

namespace Doruk.Infrastructure.Kasa;

/// <summary>
/// Windows DPAPI, makine kapsamı. Ana anahtar Windows tarafından korunur ve bu makineye bağlıdır:
/// sunucu yeniden kurulursa veya taşınırsa veri anahtarları açılamaz (bkz. docs/kurulum/iis.md, anahtar yedeği).
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class DpapiAnahtarKasasi(string entropi) : IAnahtarKasasi
{
    private readonly byte[] _entropi = Encoding.UTF8.GetBytes(entropi);

    public string Tur => "dpapi";

    public Task<byte[]> SarAsync(byte[] anahtar, CancellationToken ct) =>
        Task.FromResult(ProtectedData.Protect(anahtar, _entropi, DataProtectionScope.LocalMachine));

    public Task<byte[]> AcAsync(byte[] sarili, CancellationToken ct)
    {
        try
        {
            return Task.FromResult(ProtectedData.Unprotect(sarili, _entropi, DataProtectionScope.LocalMachine));
        }
        catch (CryptographicException e)
        {
            throw new GizliVeriException("Veri anahtarı DPAPI ile açılamadı (farklı makine veya entropi).", e);
        }
    }
}
