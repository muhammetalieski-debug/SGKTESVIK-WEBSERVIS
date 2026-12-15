namespace Doruk.Infrastructure.Kimlik;

/// <summary>Kimlik bilgisindeki özel claim adları.</summary>
public static class DorukClaims
{
    public const string TenantId = "tenant_id";

    public const string AdSoyad = "ad_soyad";

    /// <summary>
    /// Kısıtlı oturum: kullanıcı önce parolasını değiştirmeli veya TOTP kurmalıdır. Bu claim varken yalnızca
    /// <c>/api/v1/auth</c> altındaki uçlar kullanılabilir.
    /// </summary>
    public const string Kisit = "kisit";

    public const string ParolaDegisimi = "parola_degisimi";
    public const string TotpKurulumu = "totp_kurulumu";
}
