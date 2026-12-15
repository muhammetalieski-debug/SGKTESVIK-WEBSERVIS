using Doruk.Domain.Isyerleri;
using Doruk.Domain.Kiracilar;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Doruk.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.ToTable("tenants");
        b.HasKey(x => x.Id);
        b.Property(x => x.Ad).HasMaxLength(Tenant.AdMaxLength).IsRequired();
        b.Property(x => x.Tip).HasConversion<short>();
        b.Property(x => x.Surum).IsRowVersion();
    }
}

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> b)
    {
        b.ToTable("companies");
        b.HasKey(x => x.Id);
        b.Property(x => x.Unvan).HasMaxLength(Company.UnvanMaxLength).IsRequired();
        b.Property(x => x.VergiNo).HasMaxLength(11).IsFixedLength(false).IsRequired();
        b.Property(x => x.Surum).IsRowVersion();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.VergiNo }).IsUnique();
        // İşyeri → şirket yabancı anahtarı kiracı kimliğini de içerir: işyeri başka kiracının şirketine bağlanamaz.
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
    }
}

internal sealed class WorkplaceConfiguration : IEntityTypeConfiguration<Workplace>
{
    public void Configure(EntityTypeBuilder<Workplace> b)
    {
        b.ToTable("workplaces");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.Sicil);
        b.Property(x => x.SicilNo).HasMaxLength(SicilNo.Uzunluk).IsRequired();
        b.Property(x => x.MuhtasarAnahtari).HasMaxLength(17).IsRequired();
        b.Property(x => x.Unvan).HasMaxLength(Workplace.UnvanMaxLength).IsRequired();
        b.Property(x => x.Surum).IsRowVersion();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Company>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CompanyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.SicilNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.MuhtasarAnahtari });
    }
}
