using Doruk.Application.Ortak;
using Doruk.Infrastructure.Kasa;
using Doruk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace Doruk.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Sağlık kontrollerinde kullanılan etiket: trafiğe hazır olmak için gereken bağımlılıklar.</summary>
    public const string ReadyTag = "ready";

    /// <summary>
    /// Altyapı servislerini kaydeder.
    /// <list type="bullet">
    /// <item><c>ConnectionStrings:Doruk</c>: uygulama rolü (<c>doruk_app</c>, süper kullanıcı OLMAMALI; RLS'ye tabidir).</item>
    /// <item><c>ConnectionStrings:DorukAdmin</c>: tablo sahibi rol; yalnızca migration için.</item>
    /// </list>
    /// <c>ConnectionStrings:Doruk</c> tanımlı değilse veritabanı kaydı yapılmaz (veritabanısız geliştirme ve testler).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddScoped<ITenantContext, SistemTenantContext>();
        services.TryAddScoped<IIstekBaglami, Denetim.BosIstekBaglami>();
        services.AddScoped<Kimlik.OzelKapsam>();
        services.AddScoped<Application.Denetim.IDenetimZinciri, Denetim.DenetimZinciri>();
        services.AddScoped<Application.Denetim.ISgkCagriGunlugu, Loglama.SgkCagriGunlugu>();
        services.AddScoped<Application.Sgk.ISgkHataKodlari, Sgk.SgkHataKodlari>();
        services.AddScoped<Application.Sgk.IBildirimAlicilari, Sgk.BildirimAlicilari>();
        services.AddSingleton<Vizite.ViziteSorguKuyrugu>();
        services.AddDorukKasa(configuration);
        var healthChecks = services.AddHealthChecks();

        var connectionString = configuration.GetConnectionString("Doruk");
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString).Build());
            services.AddScoped<TenantConnectionInterceptor>();
            services.AddDbContext<DorukDbContext>((sp, options) =>
            {
                Yapilandir(options, sp.GetRequiredService<NpgsqlDataSource>());
                options.AddInterceptors(sp.GetRequiredService<TenantConnectionInterceptor>());
            });
            services.AddScoped<IDorukDbContext>(sp => sp.GetRequiredService<DorukDbContext>());
            healthChecks.AddCheck<PostgresHealthCheck>("postgresql", tags: [ReadyTag], timeout: TimeSpan.FromSeconds(5));
        }
        else
        {
            // Veritabanısız çalışma (geliştirme, barındırma testleri): servisler kurulabilir, veri gerektiren uçlar
            // bağlantı hatası verir. Sağlık kontrolü veritabanını denetlemez.
            services.AddDbContext<DorukDbContext>(options => Yapilandir(options, "Host=veritabani-yapilandirilmamis.invalid"));
            services.AddScoped<IDorukDbContext>(sp => sp.GetRequiredService<DorukDbContext>());
        }

        return services;
    }

    /// <summary>
    /// Bekleyen migration'ları <c>ConnectionStrings:DorukAdmin</c> (yoksa <c>Doruk</c>) ile uygular.
    /// </summary>
    public static async Task MigrateDatabaseAsync(IConfiguration configuration, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var cs = configuration.GetConnectionString("DorukAdmin");
        if (string.IsNullOrWhiteSpace(cs))
        {
            cs = configuration.GetConnectionString("Doruk");
        }

        if (string.IsNullOrWhiteSpace(cs))
        {
            return;
        }

        var options = new DbContextOptionsBuilder<DorukDbContext>();
        Yapilandir(options, cs);
        await using var db = new DorukDbContext(options.Options, new SistemTenantContext());
        await db.Database.MigrateAsync(ct).ConfigureAwait(false);
    }

    internal static void Yapilandir(DbContextOptionsBuilder options, NpgsqlDataSource dataSource) =>
        options.UseNpgsql(dataSource, o => o.MigrationsHistoryTable("__ef_migrations_history")).UseSnakeCaseNamingConvention();

    internal static void Yapilandir(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, o => o.MigrationsHistoryTable("__ef_migrations_history")).UseSnakeCaseNamingConvention();
}
