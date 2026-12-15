namespace Doruk.Infrastructure.Persistence.Migrations;

/// <summary>
/// Vizite raporları ve toplu sorgular için yetki ve RLS. Sorgu kaydını Worker sistem kapsamında (süper) okur;
/// işyeri işlemleri kiracı adına yürür.
/// </summary>
internal static class ViziteRlsSql
{
    private const string Tenant = RlsSql.TenantIfadesi;
    private const string Super = RlsSql.SuperIfadesi;

    public static readonly string Up = $"""
        GRANT SELECT, INSERT, UPDATE ON vizite_reports, vizite_queries, vizite_query_results TO doruk_app;
        -- Vizite'de kapanan raporun yerel kopyası silinir (kişisel veri en aza indirilir).
        GRANT DELETE ON vizite_reports TO doruk_app;

        ALTER TABLE vizite_reports ENABLE ROW LEVEL SECURITY;
        ALTER TABLE vizite_reports FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON vizite_reports
            USING (tenant_id = {Tenant})
            WITH CHECK (tenant_id = {Tenant});

        ALTER TABLE vizite_queries ENABLE ROW LEVEL SECURITY;
        ALTER TABLE vizite_queries FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON vizite_queries
            USING ({Super} OR tenant_id = {Tenant})
            WITH CHECK (tenant_id = {Tenant});

        ALTER TABLE vizite_query_results ENABLE ROW LEVEL SECURITY;
        ALTER TABLE vizite_query_results FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON vizite_query_results
            USING (tenant_id = {Tenant})
            WITH CHECK (tenant_id = {Tenant});
        """;

    public const string Down = """
        DROP POLICY IF EXISTS tenant_isolation ON vizite_query_results;
        DROP POLICY IF EXISTS tenant_isolation ON vizite_queries;
        DROP POLICY IF EXISTS tenant_isolation ON vizite_reports;
        REVOKE ALL ON vizite_reports, vizite_queries, vizite_query_results FROM doruk_app;
        """;
}
