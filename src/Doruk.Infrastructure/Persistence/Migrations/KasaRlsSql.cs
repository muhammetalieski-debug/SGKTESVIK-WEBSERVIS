namespace Doruk.Infrastructure.Persistence.Migrations;

/// <summary>
/// P4 kasa tabloları için yetki ve RLS: SGK kimlik bilgileri, veri anahtarları ve değiştirilemez denetim kaydı.
/// </summary>
internal static class KasaRlsSql
{
    private const string Tenant = RlsSql.TenantIfadesi;
    private const string Super = RlsSql.SuperIfadesi;
    private const string Kimlik = "coalesce(current_setting('app.kimlik_islemi', true), 'off') = 'on'";

    public static readonly string Up = $"""
        GRANT SELECT, INSERT, UPDATE, DELETE ON workplace_sgk_credentials TO doruk_app;
        GRANT SELECT, INSERT, UPDATE ON data_keys TO doruk_app;
        GRANT SELECT, INSERT ON audit_log TO doruk_app;
        -- Açılışta P3'ten kalan şifresiz oturum anahtarlarının yerinde şifrelenmesi için.
        GRANT UPDATE ON data_protection_keys TO doruk_app;

        ALTER TABLE workplace_sgk_credentials ENABLE ROW LEVEL SECURITY;
        ALTER TABLE workplace_sgk_credentials FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON workplace_sgk_credentials
            USING (tenant_id = {Tenant})
            WITH CHECK (tenant_id = {Tenant});

        -- Sistem anahtarı (tenant_id boş) herkesçe okunabilir: yalnızca sarılı hâli saklanır.
        ALTER TABLE data_keys ENABLE ROW LEVEL SECURITY;
        ALTER TABLE data_keys FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON data_keys
            USING ({Super} OR {Kimlik} OR tenant_id IS NULL OR tenant_id = {Tenant})
            WITH CHECK ({Super} OR {Kimlik} OR tenant_id = {Tenant});

        ALTER TABLE audit_log ENABLE ROW LEVEL SECURITY;
        ALTER TABLE audit_log FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON audit_log
            USING ({Super} OR tenant_id = {Tenant})
            WITH CHECK ({Super} OR tenant_id = {Tenant});

        -- Denetim kaydı değiştirilemez ve silinemez; tablo sahibi için de geçerlidir.
        CREATE FUNCTION audit_log_degistirilemez() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'audit_log kayıtları değiştirilemez veya silinemez' USING ERRCODE = '42501';
        END
        $$;
        CREATE TRIGGER audit_log_koruma BEFORE UPDATE OR DELETE ON audit_log
            FOR EACH ROW EXECUTE FUNCTION audit_log_degistirilemez();
        CREATE TRIGGER audit_log_koruma_truncate BEFORE TRUNCATE ON audit_log
            FOR EACH STATEMENT EXECUTE FUNCTION audit_log_degistirilemez();
        """;

    public const string Down = """
        DROP TRIGGER IF EXISTS audit_log_koruma_truncate ON audit_log;
        DROP TRIGGER IF EXISTS audit_log_koruma ON audit_log;
        DROP FUNCTION IF EXISTS audit_log_degistirilemez();
        DROP POLICY IF EXISTS tenant_isolation ON audit_log;
        DROP POLICY IF EXISTS tenant_isolation ON data_keys;
        DROP POLICY IF EXISTS tenant_isolation ON workplace_sgk_credentials;
        REVOKE UPDATE ON data_protection_keys FROM doruk_app;
        REVOKE ALL ON workplace_sgk_credentials, data_keys, audit_log FROM doruk_app;
        """;
}
