namespace Doruk.Infrastructure.Persistence.Migrations;

/// <summary>
/// Teşvik tabloları için yetki ve RLS. Mevzuat parametreleri ve teşvik kataloğu kiracıdan bağımsızdır: uygulama
/// rolü okur; parametre ekleme/kapama yalnızca süper yönetici işlemidir (uygulama katmanında denetlenir, silme yok).
/// </summary>
internal static class TesvikRlsSql
{
    private const string Tenant = RlsSql.TenantIfadesi;
    private static readonly string[] KiraciTablolari =
    [
        "employees", "service_records", "workplace_incentive_profiles",
        "incentive_analyses", "incentive_analysis_rows", "incentive_analysis_workplaces",
    ];

    public static readonly string Up = $"""
        GRANT SELECT, INSERT, UPDATE ON legislation_parameters, incentive_definitions TO doruk_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON {string.Join(", ", KiraciTablolari)} TO doruk_app;
        {string.Join(Environment.NewLine, KiraciTablolari.Select(t => $"""
            ALTER TABLE {t} ENABLE ROW LEVEL SECURITY;
            ALTER TABLE {t} FORCE ROW LEVEL SECURITY;
            CREATE POLICY tenant_isolation ON {t}
                USING (tenant_id = {Tenant})
                WITH CHECK (tenant_id = {Tenant});
            """))}
        """;

    public static readonly string Down = $"""
        {string.Join(Environment.NewLine, KiraciTablolari.Select(t => $"DROP POLICY IF EXISTS tenant_isolation ON {t};"))}
        REVOKE ALL ON {string.Join(", ", KiraciTablolari)}, legislation_parameters, incentive_definitions FROM doruk_app;
        """;
}
