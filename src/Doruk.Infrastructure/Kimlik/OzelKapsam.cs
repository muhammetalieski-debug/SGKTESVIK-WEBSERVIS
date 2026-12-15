namespace Doruk.Infrastructure.Kimlik;

/// <summary>
/// İstek kapsamında, normal kiracı bağlamının dışına çıkan iki dar durum için bayrak tutar:
/// <list type="bullet">
/// <item><b>Kimlik işlemi:</b> giriş sırasında kullanıcı e-postayla aranır; kiracı henüz bilinmez.</item>
/// <item><b>Kurulum:</b> uygulama açılışında ilk süper yöneticinin oluşturulması ve kasa geçişi; Worker'ın
/// sistem bakımı (zincir doğrulama, saklama süresi silmesi).</item>
/// <item><b>Kiracı adına:</b> süper yöneticinin başlattığı sistem işlemi (ör. anahtar yenileme) bir kiracının
/// verisi üzerinde, o kiracının bağlamında çalışır.</item>
/// </list>
/// Bayraklar <c>using</c> bloğuyla açılır ve blok bitince kapanır.
/// </summary>
public sealed class OzelKapsam
{
    public bool KimlikIslemi { get; private set; }

    public bool Kurulum { get; private set; }

    public Guid? KiraciAdina { get; private set; }

    public IDisposable KimlikIslemiBaslat()
    {
        KimlikIslemi = true;
        return new Kapat(() => KimlikIslemi = false);
    }

    public IDisposable KurulumBaslat()
    {
        Kurulum = true;
        return new Kapat(() => Kurulum = false);
    }

    public IDisposable KiraciAdinaBaslat(Guid tenantId)
    {
        KiraciAdina = tenantId;
        return new Kapat(() => KiraciAdina = null);
    }

    private sealed class Kapat(Action eylem) : IDisposable
    {
        public void Dispose() => eylem();
    }
}
