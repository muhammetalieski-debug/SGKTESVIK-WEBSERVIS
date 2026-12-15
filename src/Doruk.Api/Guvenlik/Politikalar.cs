namespace Doruk.Api.Guvenlik;

/// <summary>Yetkilendirme politikaları. Kısıtlı oturumlar hiçbir politikayı geçemez.</summary>
public static class Politikalar
{
    /// <summary>Oturum açmış ve kısıtsız her kullanıcı.</summary>
    public const string Kullanici = nameof(Kullanici);

    /// <summary>Kiracı oluşturma/değiştirme: yalnızca süper yönetici.</summary>
    public const string SuperYonetici = nameof(SuperYonetici);

    /// <summary>Kiracı içinde şirket, işyeri ve kullanıcı tanımlama: kiracı yöneticisi.</summary>
    public const string KiraciYonetimi = nameof(KiraciYonetimi);

    /// <summary>Kullanıcı yönetimi: kiracı yöneticisi veya süper yönetici.</summary>
    public const string KullaniciYonetimi = nameof(KullaniciYonetimi);

    /// <summary>Kiracı verisini okuma: bir kiracıya bağlı her kullanıcı.</summary>
    public const string KiraciUyesi = nameof(KiraciUyesi);
}
