namespace Doruk.Domain.Ortak;

internal static class Metin
{
    public static string Zorunlu(string? deger, string alan, int maxUzunluk)
    {
        var temiz = deger?.Trim();
        if (string.IsNullOrEmpty(temiz))
        {
            throw new DomainException($"{alan} boş olamaz.");
        }

        if (temiz.Length > maxUzunluk)
        {
            throw new DomainException($"{alan} en fazla {maxUzunluk} karakter olabilir.");
        }

        return temiz;
    }

    /// <summary>Boş veya yalnız boşluksa null; doluysa kırpılmış ve uzunluğu denetlenmiş metin.</summary>
    public static string? Istege(string? deger, string alan, int maxUzunluk) =>
        string.IsNullOrWhiteSpace(deger) ? null : Zorunlu(deger, alan, maxUzunluk);

    public static string SadeceRakam(string? deger) =>
        new((deger ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c is not '-' and not '.' and not '/').ToArray());
}
