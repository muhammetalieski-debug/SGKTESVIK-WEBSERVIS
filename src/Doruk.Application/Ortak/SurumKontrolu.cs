namespace Doruk.Application.Ortak;

internal static class SurumKontrolu
{
    /// <summary>İstemcinin gördüğü sürüm güncel değilse güncellemeyi reddeder (iyimser eşzamanlılık).</summary>
    public static void Dogrula(uint mevcut, uint istemci)
    {
        if (mevcut != istemci)
        {
            throw new ConflictException("Kayıt siz görüntüledikten sonra değiştirilmiş. Sayfayı yenileyip tekrar deneyin.");
        }
    }
}
