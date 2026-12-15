namespace Doruk.Infrastructure.Persistence.Migrations;

/// <summary>
/// P5: denetim kaydı özet zinciri ve SGK çağrı logu yetkileri.
/// <para>
/// Her firmanın (ve sistemin) ayrı bir zinciri vardır. Eklenen her kayda tetikleyici sıra numarası, önceki kaydın
/// özeti ve kendi özetini yazar: <c>hash = sha256(prev_hash || kanonik_icerik)</c>. Zincirin son durumu
/// <c>audit_chain_heads</c> tablosunda tutulur; sondan kayıt silinmesi de böylece görülür.
/// Uygulama rolü sıra/özet alanlarına değer veremez (tetikleyici her zaman üzerine yazar) ve zincir başı
/// tablosuna yazamaz.
/// </para>
/// </summary>
internal static class DenetimZinciriSql
{
    private const string Tenant = RlsSql.TenantIfadesi;
    private const string Super = RlsSql.SuperIfadesi;
    private const string Kimlik = "coalesce(current_setting('app.kimlik_islemi', true), 'off') = 'on'";

    /// <summary>Kanonik içerik: alan sırası sabit JSON dizisi; zaman UTC ve mikro saniye hassasiyetinde.</summary>
    private const string Icerik = """
        CREATE FUNCTION audit_log_icerik(r audit_log) RETURNS text LANGUAGE sql STABLE AS $$
            SELECT jsonb_build_array(
                'v1', r.id, r.tenant_id, r.user_id, r.workplace_id, r.action, r.target_type, r.target_id,
                r.result, r.details, r.ip_address, r.correlation_id,
                to_char(r.occurred_at AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US"Z"'), r.seq)::text
        $$;

        CREATE FUNCTION audit_log_ozet(r audit_log) RETURNS bytea LANGUAGE sql STABLE AS $$
            SELECT sha256(coalesce(r.prev_hash, '\x'::bytea) || convert_to(audit_log_icerik(r), 'UTF8'))
        $$;
        """;

    public static readonly string Up = $"""
        ALTER TABLE audit_log ADD COLUMN prev_hash bytea, ADD COLUMN hash bytea;

        CREATE TABLE audit_chain_heads (
            tenant_id uuid NULL,
            seq bigint NOT NULL,
            hash bytea NOT NULL,
            updated_at timestamptz NOT NULL DEFAULT now(),
            CONSTRAINT ux_audit_chain_heads_tenant UNIQUE NULLS NOT DISTINCT (tenant_id)
        );
        -- RLS açık ama FORCE değil: tablo sahibi (tetikleyici işlevi) yazabilir, uygulama yalnızca kendi
        -- zincirinin başını okuyabilir.
        ALTER TABLE audit_chain_heads ENABLE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON audit_chain_heads USING ({Super} OR tenant_id = {Tenant});
        GRANT SELECT ON audit_chain_heads TO doruk_app;

        {Icerik}

        -- Mevcut (P4) kayıtları zaman sırasıyla zincire bağla.
        SELECT set_config('app.super_admin', 'on', true);
        ALTER TABLE audit_log DISABLE TRIGGER audit_log_koruma;
        DO $$
        DECLARE
            r record;
            onceki bytea;
            zincir uuid;
            sira bigint := 0;
            ilk boolean := true;
        BEGIN
            FOR r IN SELECT id, tenant_id FROM audit_log ORDER BY tenant_id NULLS FIRST, occurred_at, id LOOP
                IF ilk OR r.tenant_id IS DISTINCT FROM zincir THEN
                    onceki := NULL; sira := 0; zincir := r.tenant_id; ilk := false;
                END IF;
                sira := sira + 1;
                UPDATE audit_log a SET seq = sira, prev_hash = onceki WHERE a.id = r.id;
                UPDATE audit_log a SET hash = audit_log_ozet(a) WHERE a.id = r.id RETURNING a.hash INTO onceki;
            END LOOP;
        END
        $$;
        ALTER TABLE audit_log ENABLE TRIGGER audit_log_koruma;
        INSERT INTO audit_chain_heads (tenant_id, seq, hash)
            SELECT DISTINCT ON (tenant_id) tenant_id, seq, hash FROM audit_log ORDER BY tenant_id, seq DESC;
        ALTER TABLE audit_log ALTER COLUMN hash SET NOT NULL;

        -- SECURITY DEFINER: zincir başı tablosuna yalnızca bu işlev (tablo sahibi yetkisiyle) yazar.
        CREATE FUNCTION audit_log_zincir() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
            SET search_path = public, pg_temp AS $$
        DECLARE
            bas audit_chain_heads%ROWTYPE;
        BEGIN
            -- Aynı zincire eşzamanlı eklemeler sıraya girer; kilit işlem sonuna kadar tutulur.
            PERFORM pg_advisory_xact_lock(hashtextextended('audit_log:' || coalesce(NEW.tenant_id::text, 'sistem'), 0));
            SELECT * INTO bas FROM audit_chain_heads h WHERE h.tenant_id IS NOT DISTINCT FROM NEW.tenant_id;
            NEW.seq := coalesce(bas.seq, 0) + 1;
            NEW.prev_hash := bas.hash;
            NEW.hash := audit_log_ozet(NEW);
            IF bas.seq IS NULL THEN
                INSERT INTO audit_chain_heads (tenant_id, seq, hash) VALUES (NEW.tenant_id, NEW.seq, NEW.hash);
            ELSE
                UPDATE audit_chain_heads h SET seq = NEW.seq, hash = NEW.hash, updated_at = now()
                    WHERE h.tenant_id IS NOT DISTINCT FROM NEW.tenant_id;
            END IF;
            RETURN NEW;
        END
        $$;
        REVOKE ALL ON FUNCTION audit_log_zincir() FROM PUBLIC;
        CREATE TRIGGER audit_log_zincir BEFORE INSERT ON audit_log
            FOR EACH ROW EXECUTE FUNCTION audit_log_zincir();

        -- Doğrulama çağıranın yetkisiyle (RLS'ye tabi) çalışır: süper yönetici tüm zincirleri görür.
        CREATE FUNCTION audit_log_dogrula()
            RETURNS TABLE (tenant_id uuid, kayit_sayisi bigint, ilk_bozuk_sira bigint, sorun text, son_ozet bytea)
            LANGUAGE sql STABLE AS $$
            WITH s AS (
                SELECT a.tenant_id, a.seq, a.prev_hash, a.hash, audit_log_ozet(a) AS hesap,
                       lag(a.hash) OVER w AS onceki_ozet, lag(a.seq) OVER w AS onceki_sira
                FROM audit_log a
                WINDOW w AS (PARTITION BY a.tenant_id ORDER BY a.seq)
            ), b AS (
                SELECT s.*, CASE
                    WHEN s.hash IS DISTINCT FROM s.hesap THEN 'ozet_uyusmuyor'
                    WHEN s.prev_hash IS DISTINCT FROM s.onceki_ozet THEN 'onceki_ozet_uyusmuyor'
                    WHEN s.seq <> coalesce(s.onceki_sira, 0) + 1 THEN 'sira_atlamasi'
                END AS sorun
                FROM s
            ), z AS (
                SELECT b.tenant_id, count(*) AS kayit, max(b.seq) AS son_sira,
                       min(b.seq) FILTER (WHERE b.sorun IS NOT NULL) AS ilk_bozuk,
                       (array_agg(b.sorun ORDER BY b.seq) FILTER (WHERE b.sorun IS NOT NULL))[1] AS sorun,
                       (array_agg(b.hash ORDER BY b.seq DESC))[1] AS son_ozet
                FROM b GROUP BY b.tenant_id
            ), y AS (
                SELECT coalesce(z.tenant_id, h.tenant_id) AS tenant_id, coalesce(z.kayit, 0) AS kayit,
                       z.ilk_bozuk, z.sorun, z.son_ozet, z.son_sira,
                       (h.seq IS DISTINCT FROM z.son_sira OR h.hash IS DISTINCT FROM z.son_ozet) AS bas_uyusmuyor
                FROM z FULL JOIN audit_chain_heads h
                    ON coalesce(h.tenant_id, '00000000-0000-0000-0000-000000000000') = coalesce(z.tenant_id, '00000000-0000-0000-0000-000000000000')
            )
            SELECT y.tenant_id, y.kayit,
                   coalesce(y.ilk_bozuk, CASE WHEN y.bas_uyusmuyor THEN coalesce(y.son_sira, 0) + 1 END),
                   coalesce(y.sorun, CASE WHEN y.bas_uyusmuyor THEN 'son_kayit_eksik' END),
                   y.son_ozet
            FROM y
            ORDER BY y.tenant_id NULLS FIRST
        $$;

        -- SGK çağrı logu: firma kendi kayıtlarını görür/yazar; saklama süresi silmesi Worker'da süper bağlamla.
        GRANT SELECT, INSERT, DELETE ON sgk_call_logs TO doruk_app;
        ALTER TABLE sgk_call_logs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE sgk_call_logs FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON sgk_call_logs
            USING ({Super} OR tenant_id = {Tenant})
            WITH CHECK (tenant_id = {Tenant});

        -- Giriş akışında (kiracı henüz bilinmezken) oturum olayları yazılabilsin.
        DROP POLICY tenant_isolation ON audit_log;
        CREATE POLICY tenant_isolation ON audit_log
            USING ({Super} OR tenant_id = {Tenant})
            WITH CHECK ({Super} OR {Kimlik} OR tenant_id = {Tenant});
        """;

    public static readonly string Down = $"""
        DROP POLICY IF EXISTS tenant_isolation ON sgk_call_logs;
        REVOKE ALL ON sgk_call_logs FROM doruk_app;
        DROP POLICY tenant_isolation ON audit_log;
        CREATE POLICY tenant_isolation ON audit_log
            USING ({Super} OR tenant_id = {Tenant})
            WITH CHECK ({Super} OR tenant_id = {Tenant});
        DROP FUNCTION IF EXISTS audit_log_dogrula();
        DROP TRIGGER IF EXISTS audit_log_zincir ON audit_log;
        DROP FUNCTION IF EXISTS audit_log_zincir();
        DROP FUNCTION IF EXISTS audit_log_ozet(audit_log);
        DROP FUNCTION IF EXISTS audit_log_icerik(audit_log);
        DROP TABLE IF EXISTS audit_chain_heads;
        ALTER TABLE audit_log DROP COLUMN IF EXISTS hash, DROP COLUMN IF EXISTS prev_hash;
        """;
}
