namespace Doruk.Api.Guvenlik;

/// <summary>Şartnamedeki beş rol. Rol adları kimlik bilgisindeki (claim) değerlerdir.</summary>
public static class Roller
{
    public const string SuperYonetici = "SuperYonetici";
    public const string KiraciYoneticisi = "KiraciYoneticisi";
    public const string Uzman = "Uzman";
    public const string Onaylayici = "Onaylayici";
    public const string Goruntuleyici = "Goruntuleyici";
}

/// <summary>Kimlik bilgisindeki özel claim adları.</summary>
public static class DorukClaims
{
    public const string TenantId = "tenant_id";
}

/// <summary>Yetkilendirme politikaları.</summary>
public static class Politikalar
{
    /// <summary>Kiracı oluşturma/değiştirme: yalnızca süper yönetici.</summary>
    public const string SuperYonetici = nameof(SuperYonetici);

    /// <summary>Kiracı içinde şirket ve işyeri tanımlama: kiracı yöneticisi (veya süper yönetici).</summary>
    public const string KiraciYonetimi = nameof(KiraciYonetimi);

    /// <summary>Kiracı verisini okuma: bir kiracıya bağlı oturum açmış her kullanıcı.</summary>
    public const string KiraciUyesi = nameof(KiraciUyesi);
}
