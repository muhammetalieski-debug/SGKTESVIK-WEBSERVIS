using Doruk.Application.Ortak;
using Doruk.Domain.Bildirimler;
using Doruk.Domain.Denetim;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Kiracilar;
using Doruk.Domain.Kullanicilar;
using Doruk.Domain.Ortak;
using Doruk.Domain.Sgk;
using Doruk.Domain.Tesvik;
using Doruk.Domain.Vizite;
using Doruk.Infrastructure.Kasa;
using Doruk.Infrastructure.Kimlik;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Infrastructure.Persistence;

/// <summary>
/// Uygulama veritabanı bağlamı. Kiracıya ait tüm tablolara iki katmanlı izolasyon uygulanır:
/// <list type="number">
/// <item>EF Core genel sorgu filtresi: <c>tenant_id = ITenantContext.TenantId</c>; işyerlerinde ayrıca
/// kullanıcının işyeri yetkisi.</item>
/// <item>PostgreSQL RLS: bağlantı açılırken oturum değişkenleri atanır (<see cref="TenantConnectionInterceptor"/>),
/// filtre unutulsa veya <c>IgnoreQueryFilters</c> kullanılsa bile başka kiracının satırı dönmez.</item>
/// </list>
/// </summary>
public sealed class DorukDbContext(DbContextOptions<DorukDbContext> options, ITenantContext tenant)
    : IdentityDbContext<Kullanici, Rol, Guid>(options), IDorukDbContext, IDataProtectionKeyContext
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Workplace> Workplaces => Set<Workplace>();

    public DbSet<IsyeriYetkisi> IsyeriYetkileri => Set<IsyeriYetkisi>();

    public DbSet<IsyeriSgkKimligi> IsyeriSgkKimlikleri => Set<IsyeriSgkKimligi>();

    public DbSet<DenetimKaydi> DenetimKayitlari => Set<DenetimKaydi>();

    public DbSet<SgkBaglantiDurumu> SgkBaglantiDurumlari => Set<SgkBaglantiDurumu>();

    public DbSet<SgkHataKodu> SgkHataKodlari => Set<SgkHataKodu>();

    public DbSet<Bildirim> Bildirimler => Set<Bildirim>();

    public DbSet<ViziteRaporu> ViziteRaporlari => Set<ViziteRaporu>();

    public DbSet<ViziteSorgusu> ViziteSorgulari => Set<ViziteSorgusu>();

    public DbSet<ViziteSorguSonucu> ViziteSorguSonuclari => Set<ViziteSorguSonucu>();

    public DbSet<MevzuatParametresi> MevzuatParametreleri => Set<MevzuatParametresi>();

    public DbSet<TesvikTanimiKaydi> TesvikTanimlari => Set<TesvikTanimiKaydi>();

    public DbSet<Personel> Personeller => Set<Personel>();

    public DbSet<HizmetKaydi> HizmetKayitlari => Set<HizmetKaydi>();

    public DbSet<IsyeriTesvikProfili> IsyeriTesvikProfilleri => Set<IsyeriTesvikProfili>();

    public DbSet<TesvikAnalizi> TesvikAnalizleri => Set<TesvikAnalizi>();

    public DbSet<TesvikAnalizSatiri> TesvikAnalizSatirlari => Set<TesvikAnalizSatiri>();

    public DbSet<TesvikAnalizIsyeri> TesvikAnalizIsyerleri => Set<TesvikAnalizIsyeri>();
    public DbSet<SgkBorcKaydi> SgkBorclari => Set<SgkBorcKaydi>();
    public DbSet<IsKazasi> IsKazalari => Set<IsKazasi>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    internal DbSet<VeriAnahtari> VeriAnahtarlari => Set<VeriAnahtari>();

    internal DbSet<SgkCagriKaydi> SgkCagriKayitlari => Set<SgkCagriKaydi>();

    // Sorgu filtrelerinde kullanılan bağlam değerleri; EF her sorguda bu özellikleri yeniden okur.
    private Guid? AktifTenantId => tenant.TenantId;

    private Guid? AktifKullaniciId => tenant.KullaniciId;

    private bool TumIsyerleri => tenant.TumIsyerleri;

    private bool AktifSuper => tenant.SuperYonetici;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(DorukDbContext).Assembly);

        builder.Entity<Company>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<IsyeriYetkisi>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<IsyeriSgkKimligi>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<SgkBaglantiDurumu>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<Bildirim>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<ViziteRaporu>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<ViziteSorgusu>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<ViziteSorguSonucu>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<Personel>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<HizmetKaydi>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<IsyeriTesvikProfili>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<TesvikAnalizi>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<TesvikAnalizSatiri>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<TesvikAnalizIsyeri>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<SgkBorcKaydi>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<IsKazasi>().HasQueryFilter(e => e.TenantId == AktifTenantId);
        builder.Entity<SgkCagriKaydi>().HasQueryFilter(e => AktifSuper || e.TenantId == AktifTenantId);
        builder.Entity<DenetimKaydi>().HasQueryFilter(e => AktifSuper || e.TenantId == AktifTenantId);
        builder.Entity<Workplace>().HasQueryFilter(e =>
            e.TenantId == AktifTenantId
            && (TumIsyerleri || IsyeriYetkileri.Any(y => y.IsyeriId == e.Id && y.KullaniciId == AktifKullaniciId && y.Sorgu)));
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // Kiracıya ait kayıt yalnızca isteği yapanın kiracısına yazılabilir.
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && entry.Entity.TenantId != tenant.TenantId)
            {
                throw new ForbiddenException("Başka bir kiracıya ait kayıt yazılamaz.");
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
