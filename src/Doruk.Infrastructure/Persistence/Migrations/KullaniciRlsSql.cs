namespace Doruk.Infrastructure.Persistence.Migrations;

/// <summary>
/// Kullanıcı, rol ve işyeri yetkisi tabloları için RLS. Ek oturum değişkeni: <c>app.kimlik_islemi</c> (on/off) —
/// yalnızca giriş akışında açılır; kullanıcı henüz doğrulanmadığı için kiracı bilinmez ve kayıt e-postayla aranır.
/// </summary>
internal static class KullaniciRlsSql
{
    private const string Tenant = RlsSql.TenantIfadesi;
    private const string Super = RlsSql.SuperIfadesi;
    private const string Kimlik = "coalesce(current_setting('app.kimlik_islemi', true), 'off') = 'on'";

    // Bağlı tablolar kullanıcı satırı görünüyorsa görünür; users tablosu RLS'ye tabi olduğu için bu kiracı filtresidir.
    private const string KullaniciGorunur = "EXISTS (SELECT 1 FROM users u WHERE u.id = user_id)";

    public static readonly string Up = $"""
        INSERT INTO roles (id, name, normalized_name, concurrency_stamp) VALUES
            (gen_random_uuid(), 'SuperYonetici',    'SUPERYONETICI',    gen_random_uuid()::text),
            (gen_random_uuid(), 'KiraciYoneticisi', 'KIRACIYONETICISI', gen_random_uuid()::text),
            (gen_random_uuid(), 'Uzman',            'UZMAN',            gen_random_uuid()::text),
            (gen_random_uuid(), 'Onaylayici',       'ONAYLAYICI',       gen_random_uuid()::text),
            (gen_random_uuid(), 'Goruntuleyici',    'GORUNTULEYICI',    gen_random_uuid()::text);

        GRANT SELECT, INSERT, UPDATE ON users TO doruk_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON user_roles, user_claims, user_logins, user_tokens, user_workplace_grants TO doruk_app;
        GRANT SELECT ON roles, role_claims TO doruk_app;
        GRANT SELECT, INSERT ON data_protection_keys TO doruk_app;
        GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO doruk_app;

        -- Girişte kullanıcının kiracı ayarları (ör. TOTP zorunluluğu) okunabilsin.
        DROP POLICY tenant_isolation ON tenants;
        CREATE POLICY tenant_isolation ON tenants
            USING ({Super} OR {Kimlik} OR id = {Tenant})
            WITH CHECK ({Super});

        ALTER TABLE users ENABLE ROW LEVEL SECURITY;
        ALTER TABLE users FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON users
            USING ({Super} OR {Kimlik} OR tenant_id = {Tenant})
            WITH CHECK ({Super} OR {Kimlik} OR tenant_id = {Tenant});

        ALTER TABLE user_roles ENABLE ROW LEVEL SECURITY;
        ALTER TABLE user_roles FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON user_roles
            USING ({KullaniciGorunur})
            WITH CHECK ({KullaniciGorunur} AND ({Super} OR NOT EXISTS (
                SELECT 1 FROM roles r WHERE r.id = role_id AND r.normalized_name = 'SUPERYONETICI')));

        ALTER TABLE user_claims ENABLE ROW LEVEL SECURITY;
        ALTER TABLE user_claims FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON user_claims USING ({KullaniciGorunur}) WITH CHECK ({KullaniciGorunur});

        ALTER TABLE user_logins ENABLE ROW LEVEL SECURITY;
        ALTER TABLE user_logins FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON user_logins USING ({KullaniciGorunur}) WITH CHECK ({KullaniciGorunur});

        ALTER TABLE user_tokens ENABLE ROW LEVEL SECURITY;
        ALTER TABLE user_tokens FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON user_tokens USING ({KullaniciGorunur}) WITH CHECK ({KullaniciGorunur});

        ALTER TABLE user_workplace_grants ENABLE ROW LEVEL SECURITY;
        ALTER TABLE user_workplace_grants FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON user_workplace_grants
            USING (tenant_id = {Tenant})
            WITH CHECK (tenant_id = {Tenant});
        """;

    public static readonly string Down = $"""
        DROP POLICY tenant_isolation ON tenants;
        CREATE POLICY tenant_isolation ON tenants
            USING ({Super} OR id = {Tenant})
            WITH CHECK ({Super});
        DROP POLICY IF EXISTS tenant_isolation ON user_workplace_grants;
        DROP POLICY IF EXISTS tenant_isolation ON user_tokens;
        DROP POLICY IF EXISTS tenant_isolation ON user_logins;
        DROP POLICY IF EXISTS tenant_isolation ON user_claims;
        DROP POLICY IF EXISTS tenant_isolation ON user_roles;
        DROP POLICY IF EXISTS tenant_isolation ON users;
        REVOKE ALL ON users, user_roles, user_claims, user_logins, user_tokens, user_workplace_grants,
            roles, role_claims, data_protection_keys FROM doruk_app;
        DELETE FROM roles;
        """;
}
