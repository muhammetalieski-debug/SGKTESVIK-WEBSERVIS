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

## Vizite (P6b)

Yalnızca `wsLogin` çağrılır; dönen belirteç saklanmaz (Vizite'de oturum kapatma metodu yoktur, belirteç 30 dakikada
düşer). Kaynaklar: WSDL (`?wsdl`) ve SGK WS_VİZİTE kılavuzu (duyuru 14.09.2022).

| wsLogin alanı | Kasadaki alan | Kılavuz |
|---|---|---|
| `kullaniciAdi` | Kullanıcı kodu (kullanıcı adı) | CHAR(11), "Kullanıcı Kodu" |
| `isyeriKodu` | Ek kod | DECIMAL(4), "İşyeri Kodu"; hata 102 "Kullanıcı Kodu Boş Olamaz". 4 haneden kısa kod da kabul edilir. |
| `isyeriSifresi` | İşyeri şifresi | CHAR(36) |

Sistem şifresi Vizite girişinde kullanılmaz (İşveren Sistemi için). Eşleme 15.12.2026'da canlı SGK ile
**doğrulandı** (kullanıcının bilgisayarından `vizite-giris-denemesi.ps1`: HTTP 200, sonuç kodu 0, belirteç döndü). Sonuç kodları: 0 başarılı (belirteç de dönmeli), 105 hatalı kimlik (deneme
sayacı), diğerleri SGK hatası; açıklamalar `sgk_error_codes` tablosuna kılavuz kaynağıyla girilmiştir.

Adres varsayılanı kılavuzdaki `https://uyg.sgk.gov.tr/Ws_Vizite/services/ViziteGonder`; WSDL'deki `soap:address`
düz HTTP ve 9093 portunu gösterir; HTTPS uçta SOAP çağrısının çalıştığı 15.12.2026'da **doğrulandı**. Servis varsayılan olarak
kapalıdır (`Sgk__Vizite__Etkin=true` ile açılır).

### Canlı deneme (kendi bilgisayarınızdan)

`deploy/araclar/vizite-giris-denemesi.ps1` aynı SOAP zarfını gönderir ve yalnızca HTTP durumu, sonuç kodu,
açıklama ve belirtecin dönüp dönmediğini yazar. Bilgiler ekranda sorulur, hiçbir yere kaydedilmez:

```powershell
powershell -ExecutionPolicy Bypass -File .\deploy\araclar\vizite-giris-denemesi.ps1
```

Hatalı denemeler SGK hesabını kilitleyebilir: arka arkaya ikiden fazla denemeyin.

## Toplu Vizite rapor sorgusu (yalnızca okuma)

| Uç | Açıklama |
|---|---|
| `POST /api/v1/vizite/sorgular` | `{ "isyeriIdleri": [...] }` veya `{}` (SORGU yetkisi olan ve kullanıcı kodu, ek kod, işyeri şifresi tanımlı tüm işyerleri). Aynı anda bir toplu sorgu. |
| `GET /api/v1/vizite/sorgular/son`, `/{id}` | İlerleme ve işyeri işyeri sonuç (başarılı / hatalı şifre / SGK hatası, rapor sayısı). |
| `GET /api/v1/vizite/raporlar` | Okunan raporlar (`isyeriId`, `vaka`, `kontrolBitis`, `ara`); işbaşı kontrol tarihi yakın olan önce. |

- Worker her 5 saniyede bekleyen sorguları yürütür; aynı anda en fazla `Vizite:EsZamanliIsyeri` (3) işyeri.
  Her işyeri için `wsLogin` + `raporAramaTarihile` çağrılır, başka metot çağrılmaz (mimari test).
- SGK her seferinde en fazla 100 açık rapor döndürür; sonrakiler için raporların SGK'da "okundu" kapatılması
  gerekir. Bu YAZMA işlemi olduğundan yapılmaz; sınıra ulaşan işyeri sonuçta işaretlenir.
- Rapor verisi sağlık verisidir: TC kimlik numarası ve ad soyad yalnızca şifreli saklanır, listede TC son iki
  hanesiyle görünür; rapor yanıtının gövdesi çağrı loguna yazılmaz.
- Hatalı şifre koruması bağlantı testiyle ortaktır.
- Raporun hangi yanıt dizisinde döndüğü ve tarih biçimi canlı sorguya kadar **DOĞRULANMADI** (üç dizi ve yaygın
  tarih biçimleri okunur).

> İşveren Sistemi (kullanıcı destekli CAPTCHA) P6c'de eklenir.
