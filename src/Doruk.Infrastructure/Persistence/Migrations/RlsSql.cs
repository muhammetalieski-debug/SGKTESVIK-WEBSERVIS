namespace Doruk.Infrastructure.Persistence.Migrations;

/// <summary>
/// Kiracı izolasyonu için PostgreSQL satır düzeyi güvenlik (RLS) tanımları.
/// <para>
/// Uygulama <c>doruk_app</c> rolüyle bağlanır. Bu rol süper kullanıcı değildir ve tablo sahibi değildir,
/// bu yüzden RLS politikalarına tabidir. Tablolar ayrıca FORCE ROW LEVEL SECURITY ile sahibine de uygulanır
/// (süper kullanıcılar her durumda RLS'yi atlar; uygulama asla süper kullanıcıyla bağlanmamalıdır).
/// </para>
/// <para>
/// Oturum değişkenleri: <c>app.tenant_id</c> (uuid veya boş) ve <c>app.super_admin</c> (on/off);
/// bağlantı her açıldığında <c>TenantConnectionInterceptor</c> tarafından atanır.
/// </para>
/// </summary>
internal static class RlsSql
{
    public const string TenantIfadesi = "NULLIF(current_setting('app.tenant_id', true), '')::uuid";
    public const string SuperIfadesi = "coalesce(current_setting('app.super_admin', true), 'off') = 'on'";

    public static readonly string Up = $"""
        DO $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'doruk_app') THEN
                CREATE ROLE doruk_app NOLOGIN;
            END IF;
        END
        $$;

        GRANT USAGE ON SCHEMA public TO doruk_app;
        GRANT SELECT, INSERT, UPDATE ON tenants, companies, workplaces TO doruk_app;

        ALTER TABLE tenants ENABLE ROW LEVEL SECURITY;
        ALTER TABLE tenants FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON tenants
            USING ({SuperIfadesi} OR id = {TenantIfadesi})
            WITH CHECK ({SuperIfadesi});

        ALTER TABLE companies ENABLE ROW LEVEL SECURITY;
        ALTER TABLE companies FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON companies
            USING (tenant_id = {TenantIfadesi})
            WITH CHECK (tenant_id = {TenantIfadesi});

        ALTER TABLE workplaces ENABLE ROW LEVEL SECURITY;
        ALTER TABLE workplaces FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON workplaces
            USING (tenant_id = {TenantIfadesi})
            WITH CHECK (tenant_id = {TenantIfadesi});
        """;

    public const string Down = """
        DROP POLICY IF EXISTS tenant_isolation ON workplaces;
        DROP POLICY IF EXISTS tenant_isolation ON companies;
        DROP POLICY IF EXISTS tenant_isolation ON tenants;
        ALTER TABLE workplaces NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE workplaces DISABLE ROW LEVEL SECURITY;
        ALTER TABLE companies NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE companies DISABLE ROW LEVEL SECURITY;
        ALTER TABLE tenants NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE tenants DISABLE ROW LEVEL SECURITY;
        REVOKE ALL ON tenants, companies, workplaces FROM doruk_app;
        """;
}
