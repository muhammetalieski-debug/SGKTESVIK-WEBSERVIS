using Doruk.Application.Ortak;
using Doruk.Infrastructure.Kimlik;

namespace Doruk.Infrastructure.Persistence;

/// <summary>
/// Kullanıcı isteği dışındaki bağlamlar (Worker, migration) için varsayılan: kiracı yok, süper yönetici değil.
/// Bu bağlamda kiracıya ait hiçbir satır görünmez. Sistem işleri (ör. Worker bakımı) yetkiyi
/// <see cref="OzelKapsam"/> ile açıkça ve dar bir blok için açar.
/// </summary>
internal sealed class SistemTenantContext : ITenantContext
{
    private readonly OzelKapsam? ozel;

    public SistemTenantContext() { }

    public SistemTenantContext(OzelKapsam ozel) => this.ozel = ozel;

    public Guid? TenantId => ozel?.KiraciAdina;

    public bool SuperYonetici => ozel?.Kurulum ?? false;

    public Guid? KullaniciId => null;

    public bool TumIsyerleri => ozel?.KiraciAdina is not null;

    public bool KimlikIslemi => ozel?.KimlikIslemi ?? false;
}
