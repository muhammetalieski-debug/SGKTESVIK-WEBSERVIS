namespace Doruk.Infrastructure.Persistence.Migrations;

/// <summary>
/// WS_VİZİTE <c>wsLogin</c> sonuç kodları; kaynak: SGK WS_VİZİTE kılavuzu (duyuru 14.09.2022), "Sonuç Kodu ve
/// Sonuç Mesajları" tablosu. Yalnızca giriş için gerekenler girilir; daha önce açıklamasız eklenmiş kod tamamlanır.
/// </summary>
internal static class ViziteHataKodlariSql
{
    public const string Kaynak = "SGK WS_VİZİTE kılavuzu (duyuru 14.09.2022), Sonuç Kodu ve Sonuç Mesajları";

    public const string Up = $"""
        INSERT INTO sgk_error_codes (service, code, message, source, first_seen_at) VALUES
            ('Vizite', '101', 'Kullanıcı Adı Boş Olamaz', '{Kaynak}', now()),
            ('Vizite', '102', 'Kullanıcı Kodu Boş Olamaz', '{Kaynak}', now()),
            ('Vizite', '103', 'Şifre Boş Olamaz', '{Kaynak}', now()),
            ('Vizite', '105', 'Kullanıcı Adı, Kullanıcı Kodu veya Şifre hatalı. Tekrar deneyin', '{Kaynak}', now()),
            ('Vizite', '106', 'Kullanıcı Adı, Kullanıcı Kodu, Token hatalı veya Token süresi dolmuştur. Tekrar token alınız.', '{Kaynak}', now())
        ON CONFLICT (service, code) DO UPDATE SET message = EXCLUDED.message, source = EXCLUDED.source
            WHERE sgk_error_codes.message IS NULL;
        """;

    public const string Down = $"""
        DELETE FROM sgk_error_codes WHERE service = 'Vizite' AND source = '{Kaynak}';
        """;
}
