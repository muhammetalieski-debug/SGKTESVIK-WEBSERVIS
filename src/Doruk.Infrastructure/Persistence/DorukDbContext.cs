using Doruk.Application.Ortak;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Kiracilar;
using Doruk.Domain.Ortak;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Infrastructure.Persistence;

/// <summary>
/// Uygulama veritabanı bağlamı. Kiracıya ait tüm tablolara iki katmanlı izolasyon uygulanır:
/// <list type="number">
/// <item>EF Core genel sorgu filtresi: <c>tenant_id = ITenantContext.TenantId</c>.</item>
/// <item>PostgreSQL RLS: bağlantı açılırken <c>app.tenant_id</c> atanır (<see cref="TenantConnectionInterceptor"/>),
/// filtre unutulsa veya <c>IgnoreQueryFilters</c> kullanılsa bile başka kiracının satırı dönmez.</item>
/// </list>
/// </summary>
public sealed class DorukDbContext(DbContextOptions<DorukDbContext> options, ITenantContext tenant)
    : DbContext(options), IDorukDbContext
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Workplace> Workplaces => Set<Workplace>();

    /// <summary>Sorgu filtresinde kullanılan kiracı; EF her sorguda bu özelliği okur.</summary>
    private Guid? AktifTenantId => tenant.TenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DorukDbContext).Assembly);

        modelBuilder.Entity<Company>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        modelBuilder.Entity<Workplace>().HasQueryFilter(e => e.TenantId == AktifTenantId);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // Kiracıya ait yeni kayıt yalnızca isteği yapanın kiracısına yazılabilir.
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified && entry.Entity.TenantId != tenant.TenantId)
            {
                throw new ForbiddenException("Başka bir kiracıya ait kayıt yazılamaz.");
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
