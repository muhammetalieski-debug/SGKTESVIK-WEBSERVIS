namespace Doruk.Infrastructure.Persistence.Migrations;

/// <summary>SGK borç kayıtları ve iş kazaları için yetki ve kiracı yalıtımı (RLS).</summary>
internal static class BorcKazaRlsSql
{
    private const string Tenant = RlsSql.TenantIfadesi;
    private static readonly string[] Tablolar = ["sgk_debts", "work_accidents"];

    public static readonly string Up = $"""
        GRANT SELECT, INSERT, UPDATE, DELETE ON {string.Join(", ", Tablolar)} TO doruk_app;
        {string.Join(Environment.NewLine, Tablolar.Select(t => $"""
            ALTER TABLE {t} ENABLE ROW LEVEL SECURITY;
            ALTER TABLE {t} FORCE ROW LEVEL SECURITY;
            CREATE POLICY tenant_isolation ON {t}
                USING (tenant_id = {Tenant})
                WITH CHECK (tenant_id = {Tenant});
            """))}
        """;

    public static readonly string Down = $"""
        {string.Join(Environment.NewLine, Tablolar.Select(t => $"DROP POLICY IF EXISTS tenant_isolation ON {t};"))}
        REVOKE ALL ON {string.Join(", ", Tablolar)} FROM doruk_app;
        """;
}
