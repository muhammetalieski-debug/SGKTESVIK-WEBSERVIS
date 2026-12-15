using Doruk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Doruk.IntegrationTests;

/// <summary>
/// P4'te yazılmış denetim kayıtları P5 geçişinde zaman sırasıyla zincire bağlanır; geçiş geri alınabilir.
/// Ayrı, geçici bir veritabanında çalışır.
/// </summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class DenetimGecisTests(PostgresFixture pg)
{
    private const string P4 = "20261215154458_SgkKasa";

    [Fact]
    public async Task P4_kayitlari_zincire_baglanir_ve_gecis_geri_alinabilir()
    {
        var dbAdi = $"doruk_gecis_{Guid.NewGuid():N}"[..28];
        var sunucu = new NpgsqlConnectionStringBuilder(pg.AdminConnectionString) { Database = "postgres" }.ConnectionString;
        await Calistir(sunucu, $"CREATE DATABASE {dbAdi}");
        var cs = new NpgsqlConnectionStringBuilder(pg.AdminConnectionString) { Database = dbAdi }.ConnectionString;
        try
        {
            var options = new DbContextOptionsBuilder<DorukDbContext>();
            Doruk.Infrastructure.DependencyInjection.Yapilandir(options, cs);
            await using var db = new DorukDbContext(options.Options, new SistemTenantContext());
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(P4);

            var firma = Guid.NewGuid();
            await Calistir(cs, $$"""
                INSERT INTO tenants (id, ad, tip, aktif, olusturma_zamani) VALUES ('{{firma}}', 'Geçiş', 1, true, now());
                INSERT INTO audit_log (id, tenant_id, user_id, action, target_type, target_id, details, occurred_at) VALUES
                    (gen_random_uuid(), NULL, NULL, 'kasa.anahtar_yenile', 'sistem', NULL, '{"firmaSayisi":1}', now() - interval '3 min'),
                    (gen_random_uuid(), '{{firma}}', NULL, 'sgk_kimlik.yaz', 'isyeri', 'x', '{"alanlar":["SistemSifresi"]}', now() - interval '2 min'),
                    (gen_random_uuid(), '{{firma}}', NULL, 'sgk_kimlik.sil', 'isyeri', 'x', NULL, now() - interval '1 min'),
                    (gen_random_uuid(), NULL, NULL, 'kasa.anahtar_yenile', 'sistem', NULL, NULL, now());
                """);

            await migrator.MigrateAsync();
            var zincirler = await Sorgu(cs, "SELECT coalesce(tenant_id::text, 'sistem') || ':' || kayit_sayisi || ':' || coalesce(sorun, 'saglam') FROM audit_log_dogrula()");
            Assert.Equal(["sistem:2:saglam", $"{firma}:2:saglam"], zincirler);
            Assert.Equal(["sgk_kimlik.yaz:1", "sgk_kimlik.sil:2"],
                await Sorgu(cs, $"SELECT action || ':' || seq FROM audit_log WHERE tenant_id = '{firma}' ORDER BY seq"));

            // Geçiş sonrası eklenen kayıt zincire devam eder.
            await Calistir(cs, $"INSERT INTO audit_log (id, tenant_id, action, target_type, occurred_at, result) VALUES (gen_random_uuid(), '{firma}', 'test', 'test', now(), 'Basarili')");
            Assert.Equal(["3"], await Sorgu(cs, $"SELECT max(seq)::text FROM audit_log WHERE tenant_id = '{firma}'"));

            await migrator.MigrateAsync(P4);
            Assert.Equal(["0"], await Sorgu(cs, "SELECT count(*)::text FROM information_schema.columns WHERE table_name = 'audit_log' AND column_name IN ('seq', 'hash', 'prev_hash')"));
            Assert.Equal(["5"], await Sorgu(cs, "SELECT count(*)::text FROM audit_log"));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await Calistir(sunucu, $"DROP DATABASE IF EXISTS {dbAdi} WITH (FORCE)");
        }
    }

    private static async Task Calistir(string cs, string sql)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<List<string>> Sorgu(string cs, string sql)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var r = await cmd.ExecuteReaderAsync();
        var l = new List<string>();
        while (await r.ReadAsync())
        {
            l.Add(r.GetString(0));
        }

        return l;
    }
}
