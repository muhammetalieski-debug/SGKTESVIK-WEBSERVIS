using Doruk.Application.Ortak;

namespace Doruk.Infrastructure.Persistence;

/// <summary>
/// Kullanıcı isteği dışındaki bağlamlar (Worker, migration) için varsayılan: kiracı yok, süper yönetici değil.
/// Bu bağlamda kiracıya ait hiçbir satır görünmez; kiracı bazlı işler kendi bağlamını açıkça kurar.
/// </summary>
internal sealed class SistemTenantContext : ITenantContext
{
    public Guid? TenantId => null;

    public bool SuperYonetici => false;

    public Guid? KullaniciId => null;

    public bool TumIsyerleri => false;

    public bool KimlikIslemi => false;
}
