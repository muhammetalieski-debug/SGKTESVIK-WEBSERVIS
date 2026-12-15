namespace Doruk.Domain.Sgk;

/// <summary>
/// SGK hata kodu → Türkçe açıklama. Firmalar arası ortaktır (kiracıya ait değildir). Yalnızca kaynağı belli
/// (kılavuz, resmî duyuru) açıklamalar girilir; SGK'nın döndürdüğü bilinmeyen kod <see cref="Tanimsiz"/> olarak
/// eklenir ve açıklaması boş kalır.
/// </summary>
public sealed class SgkHataKodu
{
    public const int KodMaxLength = 50;
    public const int MesajMaxLength = 500;
    public const int KaynakMaxLength = 300;

    private SgkHataKodu() { }

    public SgkHataKodu(SgkServisi servis, string kod, string? mesaj, string? kaynak, DateTimeOffset zaman)
    {
        Servis = servis;
        Kod = kod.Length <= KodMaxLength ? kod : kod[..KodMaxLength];
        Mesaj = mesaj;
        Kaynak = kaynak;
        IlkGorulme = zaman;
    }

    public SgkServisi Servis { get; private set; }
    public string Kod { get; private set; } = string.Empty;

    /// <summary>Türkçe açıklama; boşsa kod tanımsızdır.</summary>
    public string? Mesaj { get; private set; }

    /// <summary>Açıklamanın kaynağı (ör. kılavuz adı ve bölümü).</summary>
    public string? Kaynak { get; private set; }

    public DateTimeOffset IlkGorulme { get; private set; }

    public bool Tanimsiz => Mesaj is null;
}
