# SGK bağlantı testi (P6a)

Bağlantı testi, işyerinin kasadaki SGK bilgileriyle **yalnızca giriş** dener ve oturumu kapatır. SGK'ya veri
gönderilmez; bu yüzden işyerinde SORGU yetkisi yeterlidir.

## Uçlar

| Uç | Açıklama |
|---|---|
| `GET /api/v1/isyerleri/{id}/baglanti-testi` | Her servis için son deneme, sonuç, ardışık hatalı şifre sayısı ve testin durdurulup durdurulmadığı. |
| `POST /api/v1/isyerleri/{id}/baglanti-testi` | Gövde `{ "servis": "Vizite" }` veya `"IsverenSistemi"`. |
| `GET /api/v1/bildirimler?okunmamis=true` | Oturumdaki kullanıcının uygulama içi bildirimleri. |
| `POST /api/v1/bildirimler/{id}/okundu` | Bildirimi okundu işaretler. |

Sonuçlar: `Basarili`, `HataliKimlik`, `EksikKimlik` (kasada gereken alan yok, SGK çağrılmadı), `SgkHatasi`,
`ErisimHatasi` (ağ, zaman aşımı, SGK'nın geçici hatası), `EtkinDegil` (servis istemcisi yok veya kapalı).

## Korumalar

- **Deneme sınırı:** aynı işyeri ve servis için dakikada bir test (HTTP 429). Eşzamanlı ikinci istek 409 alır;
  SGK iki kez çağrılmaz.
- **Hesap kilidi koruması:** arka arkaya 2 hatalı şifreden sonra test durur (HTTP 409). Kasadaki bilgiler
  güncellenince kilit kendiliğinden kalkar.
- **Yeniden deneme:** yalnızca ağ hatası, zaman aşımı ve HTTP 502/503/504'te, en fazla 2 kez. HTTP 500 (SOAP hatası,
  hatalı şifre dahil) yeniden denenmez. Her servisin ayrı devre kesicisi vardır.
- Şifreler yalnızca bellekte çözülür. Sonuç, kasa kaydına (`last_test_result`), maskelenmiş olarak SGK çağrı loguna
  (`sgk_call_logs`) ve denetim kaydına (`sgk.baglanti_testi`) yazılır; şifre, kullanıcı adı ve oturum anahtarı
  hiçbirine girmez.
- Hatalı şifre ve erişim hatası, işyerinde ONAY yetkisi olanlara ve kiracı yöneticilerine uygulama içi bildirim
  olarak gider (e-posta yok).
- SGK'nın döndürdüğü bilinmeyen hata kodu `sgk_error_codes` tablosuna **açıklamasız** eklenir. Açıklama yalnızca
  kaynağı belli olduğunda (kılavuz, resmî duyuru) `message` ve `source` sütunlarıyla girilir.

## Ayarlar

```json
"Sgk": {
  "Vizite":         { "Etkin": false, "Adres": null, "DenemeZamanAsimiSaniye": 20, "ToplamZamanAsimiSaniye": 60 },
  "IsverenSistemi": { "Etkin": false, "Adres": null, "DenemeZamanAsimiSaniye": 20, "ToplamZamanAsimiSaniye": 60 }
}
```

Ortam değişkeniyle: `Sgk__Vizite__Etkin=true`, `Sgk__Vizite__Adres=...`. Servisler varsayılan olarak kapalıdır.
Adres yalnızca resmî kaynaktan doğrulanmış olarak girilir.

> P6a'da gerçek SGK istemcisi yoktur; testler sahte SGK sunucusuyla çalışır. Vizite istemcisi P6b'de, İşveren
> Sistemi (kullanıcı destekli CAPTCHA) P6c'de eklenir.
