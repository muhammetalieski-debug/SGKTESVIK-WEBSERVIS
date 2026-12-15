using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Doruk.Infrastructure.Persistence;

/// <summary><c>dotnet ef</c> araçları için. Bağlantı yalnızca <c>dotnet ef database update</c> sırasında kullanılır.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<DorukDbContext>
{
    public DorukDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__DorukAdmin") ?? "Host=localhost;Database=doruk_design";
        var options = new DbContextOptionsBuilder<DorukDbContext>();
        DependencyInjection.Yapilandir(options, cs);
        return new DorukDbContext(options.Options, new SistemTenantContext());
    }
}
