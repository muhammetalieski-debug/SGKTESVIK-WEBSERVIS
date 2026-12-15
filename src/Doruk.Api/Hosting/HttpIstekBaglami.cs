using Doruk.Application.Ortak;

namespace Doruk.Api.Hosting;

/// <summary>
/// Denetim kaydı için istemci IP adresi (güvenilen vekil başlıkları işlendikten sonra) ve korelasyon kimliği.
/// </summary>
internal sealed class HttpIstekBaglami(IHttpContextAccessor accessor) : IIstekBaglami
{
    public string? IpAdresi
    {
        get
        {
            var ip = accessor.HttpContext?.Connection.RemoteIpAddress;
            if (ip is null)
            {
                return null;
            }

            return (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
        }
    }

    public string? KorelasyonId => accessor.HttpContext?.TraceIdentifier;
}
