using Doruk.Application.Ortak;

namespace Doruk.Api.Guvenlik;

/// <summary>Kiracı bağlamını yalnızca doğrulanmış kimlik bilgisinden okur; istek başlığı veya gövdesinden asla.</summary>
internal sealed class HttpTenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    public Guid? TenantId
    {
        get
        {
            var user = accessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
            {
                return null;
            }

            return Guid.TryParse(user.FindFirst(DorukClaims.TenantId)?.Value, out var id) ? id : null;
        }
    }

    public bool SuperYonetici =>
        accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user && user.IsInRole(Roller.SuperYonetici);
}
