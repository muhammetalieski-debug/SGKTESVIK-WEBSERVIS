using Npgsql;

namespace Doruk.IntegrationTests;

/// <summary>
/// Veritabanı düzeyindeki izolasyon: uygulama filtresi hiç yokmuş gibi doğrudan SQL ile <c>doruk_app</c> rolü
/// üzerinden denenir. RLS, filtrenin unutulduğu bir koda karşı son savunma hattıdır.
/// </summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class RlsTests(PostgresFixture pg) : IAsyncLifetime
{
    private readonly Guid _a = Guid.CreateVersion7();
    private readonly Guid _b = Guid.CreateVersion7();
    private readonly Guid _aSirket = Guid.CreateVersion7();
    private readonly Guid _bSirket = Guid.CreateVersion7();
    private readonly Guid _aKullanici = Guid.CreateVersion7();
    private readonly Guid _bKullanici = Guid.CreateVersion7();

    public async Task InitializeAsync()
    {
        // Tohum veri tablo sahibi rolüyle yazılır (RLS'yi aşan tek yol migration/yönetici bağlantısıdır).
        await using var conn = new NpgsqlConnection(pg.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO tenants (id, ad, tip, aktif, olusturma_zamani) VALUES (@a, 'RLS A', 2, true, now()), (@b, 'RLS B', 2, true, now());
            INSERT INTO companies (id, tenant_id, unvan, vergi_no) VALUES (@as, @a, 'A Ltd', '1111111111'), (@bs, @b, 'B Ltd', '1111111111');
            INSERT INTO users (id, tenant_id, ad_soyad, aktif, parola_degistirmeli, olusturma_zamani, email_confirmed,
                               phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count)
            VALUES (@ak, @a, 'Test A', true, false, now(), false, false, false, true, 0),
                   (@bk, @b, 'Test B', true, false, now(), false, false, false, true, 0);
            """, conn);
        cmd.Parameters.AddWithValue("a", _a);
        cmd.Parameters.AddWithValue("b", _b);
        cmd.Parameters.AddWithValue("as", _aSirket);
        cmd.Parameters.AddWithValue("bs", _bSirket);
        cmd.Parameters.AddWithValue("ak", _aKullanici);
        cmd.Parameters.AddWithValue("bk", _bKullanici);
        await cmd.ExecuteNonQueryAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Uygulama_rolu_superuser_degil_ve_RLS_atlayamaz()
    {
        await using var conn = await AppBaglan(null);
        var (super, bypass) = await Tek<(bool, bool)>(conn, "SELECT rolsuper, rolbypassrls FROM pg_roles WHERE rolname = current_user",
            r => (r.GetBoolean(0), r.GetBoolean(1)));

        Assert.False(super);
        Assert.False(bypass);
    }

    [Fact]
    public async Task Kiraci_atanmamissa_hicbir_satir_gorunmez()
    {
        await using var conn = await AppBaglan(null);

        Assert.Equal(0L, await Sayi(conn, "SELECT count(*) FROM companies"));
        Assert.Equal(0L, await Sayi(conn, "SELECT count(*) FROM tenants"));
    }

    [Fact]
    public async Task Filtresiz_sorguda_bile_yalnizca_kendi_kiracisi_gorunur()
    {
        await using var conn = await AppBaglan(_a);

        var idler = await Liste(conn, "SELECT tenant_id FROM companies WHERE id = ANY(@ids)", _aSirket, _bSirket);

        Assert.Equal([_a], idler);
    }

    [Fact]
    public async Task Baska_kiraci_adina_satir_eklenemez()
    {
        await using var conn = await AppBaglan(_a);
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO companies (id, tenant_id, unvan, vergi_no) VALUES (gen_random_uuid(), @b, 'Sahte', '9999999999')", conn);
        cmd.Parameters.AddWithValue("b", _b);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task Baska_kiracinin_satiri_guncellenemez_ve_kendi_satiri_baskasina_tasinamaz()
    {
        await using var conn = await AppBaglan(_a);

        await using (var guncelle = new NpgsqlCommand("UPDATE companies SET unvan = 'Ele geçirildi' WHERE id = @bs", conn))
        {
            guncelle.Parameters.AddWithValue("bs", _bSirket);
            Assert.Equal(0, await guncelle.ExecuteNonQueryAsync());
        }

        await using var tasi = new NpgsqlCommand("UPDATE companies SET tenant_id = @b WHERE id = @as", conn);
        tasi.Parameters.AddWithValue("b", _b);
        tasi.Parameters.AddWithValue("as", _aSirket);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => tasi.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task Super_yonetici_olmayan_kiraci_olusturamaz()
    {
        await using var conn = await AppBaglan(_a);
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO tenants (id, ad, tip, aktif, olusturma_zamani) VALUES (gen_random_uuid(), 'Yetkisiz', 9, true, now())", conn);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task Isyeri_baska_kiracinin_sirketine_baglanamaz_RLS_atlansa_bile()
    {
        // Yönetici bağlantısı RLS'yi atlar; bileşik yabancı anahtar (tenant_id, company_id) yine engeller.
        await using var conn = new NpgsqlConnection(pg.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO workplaces (id, tenant_id, company_id, sicil_no, muhtasar_anahtari, unvan, alt_isveren_mi, aktif)
            VALUES (gen_random_uuid(), @a, @bs, '21234010212345670060123000', '01021234567006000', 'Çapraz', false, true)
            """, conn);
        cmd.Parameters.AddWithValue("a", _a);
        cmd.Parameters.AddWithValue("bs", _bSirket);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ex.SqlState);
    }

    [Fact]
    public async Task Baska_kiracinin_kullanicilari_gorunmez_ve_guncellenemez()
    {
        await using var conn = await AppBaglan(_a);

        var idler = await Liste(conn, "SELECT id FROM users WHERE id = ANY(@ids)", _aKullanici, _bKullanici);
        Assert.Equal([_aKullanici], idler);

        await using var cmd = new NpgsqlCommand("UPDATE users SET aktif = false WHERE id = @bk", conn);
        cmd.Parameters.AddWithValue("bk", _bKullanici);
        Assert.Equal(0, await cmd.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task Baska_kiracinin_kullanicisina_rol_atanamaz()
    {
        await using var conn = await AppBaglan(_a);
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO user_roles (user_id, role_id) SELECT @bk, id FROM roles WHERE normalized_name = 'UZMAN'", conn);
        cmd.Parameters.AddWithValue("bk", _bKullanici);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task Super_yonetici_olmayan_super_yonetici_rolu_veremez()
    {
        await using var conn = await AppBaglan(_a);
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO user_roles (user_id, role_id) SELECT @ak, id FROM roles WHERE normalized_name = 'SUPERYONETICI'", conn);
        cmd.Parameters.AddWithValue("ak", _aKullanici);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task Kiraci_atanmamissa_kullanici_gorunmez()
    {
        await using var conn = await AppBaglan(null);

        Assert.Equal(0L, await Sayi(conn, "SELECT count(*) FROM users"));
    }

    private async Task<NpgsqlConnection> AppBaglan(Guid? tenant)
    {
        var conn = new NpgsqlConnection(pg.AppConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, false), set_config('app.super_admin', 'off', false)", conn);
        cmd.Parameters.AddWithValue("t", tenant?.ToString() ?? string.Empty);
        await cmd.ExecuteNonQueryAsync();
        return conn;
    }

    private static async Task<long> Sayi(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<T> Tek<T>(NpgsqlConnection conn, string sql, Func<NpgsqlDataReader, T> oku)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var r = await cmd.ExecuteReaderAsync();
        await r.ReadAsync();
        return oku(r);
    }

    private static async Task<List<Guid>> Liste(NpgsqlConnection conn, string sql, params Guid[] ids)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("ids", ids);
        await using var r = await cmd.ExecuteReaderAsync();
        var sonuc = new List<Guid>();
        while (await r.ReadAsync())
        {
            sonuc.Add(r.GetGuid(0));
        }

        return sonuc;
    }
}
