using Npgsql;

namespace Doruk.IntegrationTests;

/// <summary>
/// Her test çalıştırması için geçici bir veritabanı oluşturur, migration'ları sahibi (admin) rolüyle uygular ve
/// uygulama bağlantısı için RLS'ye tabi <c>doruk_app</c> rolünü kullanır.
/// <para>
/// Gerekli ortam değişkeni: <c>DORUK_TEST_PG_ADMIN</c> — CREATEDB ve CREATEROLE yetkili bir rolün bağlantı dizesi,
/// örn. <c>Host=localhost;Username=postgres;Password=...</c>. CI'da PostgreSQL servisiyle sağlanır.
/// </para>
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string AdminEnv = "DORUK_TEST_PG_ADMIN";

    private readonly string _dbAdi = $"doruk_test_{Guid.NewGuid():N}"[..30];
    private readonly string _appParola = Guid.NewGuid().ToString("N");
    private string _sunucuAdmin = string.Empty;

    public string AdminConnectionString { get; private set; } = string.Empty;

    public string AppConnectionString { get; private set; } = string.Empty;

    /// <summary>Bu test veritabanı için geçici yerel kasa anahtarı (tüm fabrikalar aynısını kullanmalı).</summary>
    public string KasaAnahtari { get; } = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

    public async Task InitializeAsync()
    {
        _sunucuAdmin = Environment.GetEnvironmentVariable(AdminEnv)
            ?? throw new InvalidOperationException(
                $"Entegrasyon testleri gerçek PostgreSQL ister. {AdminEnv} ortam değişkenini tanımlayın (README > Geliştirme).");

        await using (var conn = new NpgsqlConnection(_sunucuAdmin))
        {
            await conn.OpenAsync();
            await Calistir(conn, $"CREATE DATABASE {_dbAdi}");
            // Rol küme genelidir; testler için parolası her çalıştırmada yenilenir.
            await Calistir(conn, $"""
                DO $$ BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'doruk_app') THEN
                        CREATE ROLE doruk_app LOGIN PASSWORD '{_appParola}' NOSUPERUSER NOBYPASSRLS;
                    ELSE
                        ALTER ROLE doruk_app LOGIN PASSWORD '{_appParola}' NOSUPERUSER NOBYPASSRLS;
                    END IF;
                END $$;
                """);
        }

        AdminConnectionString = new NpgsqlConnectionStringBuilder(_sunucuAdmin) { Database = _dbAdi }.ConnectionString;
        AppConnectionString = new NpgsqlConnectionStringBuilder(_sunucuAdmin)
        {
            Database = _dbAdi,
            Username = "doruk_app",
            Password = _appParola,
        }.ConnectionString;

        var config = new Microsoft.Extensions.Configuration.ConfigurationManager();
        config["ConnectionStrings:DorukAdmin"] = AdminConnectionString;
        await Doruk.Infrastructure.DependencyInjection.MigrateDatabaseAsync(config);
    }

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var conn = new NpgsqlConnection(_sunucuAdmin);
        await conn.OpenAsync();
        await Calistir(conn, $"DROP DATABASE IF EXISTS {_dbAdi} WITH (FORCE)");
    }

    private static async Task Calistir(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition(Ad)]
public sealed class PostgresTestGrubu : ICollectionFixture<PostgresFixture>
{
    public const string Ad = "PostgreSQL";
}
