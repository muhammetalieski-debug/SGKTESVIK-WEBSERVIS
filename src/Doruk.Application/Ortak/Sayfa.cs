namespace Doruk.Application.Ortak;

/// <summary>Sayfalı liste yanıtı.</summary>
public sealed record Sayfa<T>(IReadOnlyList<T> Kayitlar, int Toplam, int SayfaNo, int Boyut);

/// <summary>Sayfalama isteği. Boyut 1–200 arasına sıkıştırılır.</summary>
public sealed record SayfaIstegi(int SayfaNo = 1, int Boyut = 50)
{
    public const int MaxBoyut = 200;

    public int GecerliSayfa => Math.Max(1, SayfaNo);

    public int GecerliBoyut => Math.Clamp(Boyut, 1, MaxBoyut);

    public int Atla => (GecerliSayfa - 1) * GecerliBoyut;
}
