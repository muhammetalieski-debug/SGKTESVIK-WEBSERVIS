using Doruk.Domain.Denetim;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Kiracilar;
using Doruk.Domain.Kullanicilar;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Ortak;

/// <summary>Uygulama katmanının veri erişim sözleşmesi. Kiracı filtresi uygulamada otomatik uygulanır.</summary>
public interface IDorukDbContext
{
    DbSet<Tenant> Tenants { get; }

    DbSet<Company> Companies { get; }

    DbSet<Workplace> Workplaces { get; }

    DbSet<IsyeriYetkisi> IsyeriYetkileri { get; }

    DbSet<IsyeriSgkKimligi> IsyeriSgkKimlikleri { get; }

    DbSet<DenetimKaydi> DenetimKayitlari { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
