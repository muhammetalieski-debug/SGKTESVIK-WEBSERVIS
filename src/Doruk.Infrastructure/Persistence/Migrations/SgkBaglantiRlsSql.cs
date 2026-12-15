namespace Doruk.Infrastructure.Persistence.Migrations;

/// <summary>
/// P6a tabloları için yetki ve RLS: bağlantı durumu ve bildirimler kiracıya aittir; hata kodu sözlüğü firmalar arası
/// ortaktır (uygulama okur ve bilinmeyen kodu ekler, değiştiremez ve silemez).
/// </summary>
internal static class SgkBaglantiRlsSql
{
    private const string Tenant = RlsSql.TenantIfadesi;

    public static readonly string Up = $"""
        GRANT SELECT, INSERT, UPDATE ON sgk_connection_status TO doruk_app;
        GRANT SELECT, INSERT, UPDATE ON notifications TO doruk_app;
        GRANT SELECT, INSERT ON sgk_error_codes TO doruk_app;

        ALTER TABLE sgk_connection_status ENABLE ROW LEVEL SECURITY;
        ALTER TABLE sgk_connection_status FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON sgk_connection_status
            USING (tenant_id = {Tenant})
            WITH CHECK (tenant_id = {Tenant});

        ALTER TABLE notifications ENABLE ROW LEVEL SECURITY;
        ALTER TABLE notifications FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON notifications
            USING (tenant_id = {Tenant})
            WITH CHECK (tenant_id = {Tenant});
        """;

    public const string Down = """
        DROP POLICY IF EXISTS tenant_isolation ON notifications;
        DROP POLICY IF EXISTS tenant_isolation ON sgk_connection_status;
        REVOKE ALL ON sgk_connection_status, notifications, sgk_error_codes FROM doruk_app;
        """;
}
