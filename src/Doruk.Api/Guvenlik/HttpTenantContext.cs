using System.Security.Claims;
using Doruk.Application.Ortak;
using Doruk.Infrastructure.Kimlik;

namespace Doruk.Api.Guvenlik;

/// <summary>Kiracı bağlamını yalnızca doğrulanmış kimlik bilgisinden okur; istek başlığı veya gövdesinden asla.</summary>
internal sealed class HttpTenantContext(IHttpContextAccessor accessor, OzelKapsam ozel) : ITenantContext
{
    private ClaimsPrincipal? Kullanici =>
        accessor.HttpContext?.User is { Identity.IsAuthenticated: true } u ? u : null;

    public Guid? TenantId => ozel.KiraciAdina ?? (Guid.TryParse(Kullanici?.FindFirstValue(DorukClaims.TenantId), out var id) ? id : null);

    public bool SuperYonetici => ozel.Kurulum || (Kullanici?.IsInRole(Roller.SuperYonetici) ?? false);

    public Guid? KullaniciId => Guid.TryParse(Kullanici?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public bool TumIsyerleri => ozel.KiraciAdina is not null || Kullanici is { } u && (u.IsInRole(Roller.KiraciYoneticisi) || u.IsInRole(Roller.SuperYonetici));

    public bool KimlikIslemi => ozel.KimlikIslemi;
}
