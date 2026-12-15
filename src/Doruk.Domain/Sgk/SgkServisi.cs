namespace Doruk.Domain.Sgk;

/// <summary>Bağlantı testi yapılan SGK servisleri.</summary>
public enum SgkServisi
{
    /// <summary>Vizite web servisi (SOAP). İstemci WSDL'den üretilir (P6b).</summary>
    Vizite,

    /// <summary>İşveren Sistemi ekranları; kullanıcı destekli CAPTCHA oturumu (P6c).</summary>
    IsverenSistemi,
}

/// <summary>Bağlantı testinin sonucu.</summary>
public enum BaglantiSonucu
{
    Basarili,

    /// <summary>SGK kullanıcı adını veya şifreyi kabul etmedi.</summary>
    HataliKimlik,

    /// <summary>Servis için gereken bilgiler kasada yok; SGK çağrılmadı.</summary>
    EksikKimlik,

    /// <summary>SGK bir hata kodu döndürdü (kimlik dışı).</summary>
    SgkHatasi,

    /// <summary>Ağ hatası, zaman aşımı veya SGK'nın geçici hatası.</summary>
    ErisimHatasi,

    /// <summary>Servisin istemcisi henüz yok veya yapılandırmada kapalı; SGK çağrılmadı.</summary>
    EtkinDegil,
}
