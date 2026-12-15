using Doruk.Application.Sgk;
using Doruk.Infrastructure.Kimlik;
using Doruk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Infrastructure.Sgk;

/// <summary>İşyeri bildirimlerinin alıcıları: kiracının etkin yöneticileri ve işyerinde ONAY yetkisi olan etkin kullanıcılar.</summary>
internal sealed class BildirimAlicilari(DorukDbContext db) : IBildirimAlicilari
{
    public async Task<IReadOnlyList<Guid>> IsyeriSorumlulariAsync(Guid tenantId, Guid isyeriId, CancellationToken ct)
    {
        var yoneticiRolu = Roller.KiraciYoneticisi.ToUpperInvariant();
        return await db.Users.AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.Aktif)
            .Where(u =>
                db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.NormalizedName == yoneticiRolu))
                || db.IsyeriYetkileri.Any(y => y.KullaniciId == u.Id && y.IsyeriId == isyeriId && y.Onay))
            .Select(u => u.Id)
            .ToListAsync(ct).ConfigureAwait(false);
    }
}
