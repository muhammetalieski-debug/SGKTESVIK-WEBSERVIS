# Denetim kaydı ve teknik loglar

## Denetim kaydı (`audit_log`)

Önemli her işlem kim, ne zaman, hangi firma ve işyerinde, ne yaptı ve sonucu ne oldu bilgisiyle yazılır.
Şifre, e-posta, TC kimlik numarası veya başka kişisel veri yazılmaz; IP adresi tutulur. Kayıtlar silinmez.

| İşlem | Açıklama |
| --- | --- |
| `oturum.giris` | Başarılı / başarısız giriş (neden: `parola`, `kilitli`, `totp`, `kurtarma_kodu`, `bilinmeyen`, `pasif`) |
| `oturum.parola_dogrulandi` | Parola doğru, TOTP adımı bekleniyor |
| `oturum.cikis`, `oturum.parola_degistir`, `oturum.totp_kurulum`, `oturum.totp_etkinlestir` | Oturum ve hesap güvenliği |
| `kullanici.olustur`, `kullanici.guncelle`, `kullanici.kilit_ac`, `kullanici.isyeri_yetkileri` | Kullanıcı yönetimi (roller ve yetkiler ayrıntıda) |
| `kiraci.*`, `sirket.*`, `isyeri.*` | Yapı tanımları |
| `sgk_kimlik.yaz`, `sgk_kimlik.sil` | SGK şifre kasası (yalnızca alan adları) |
| `kasa.anahtar_yenile`, `denetim.zincir_dogrula`, `kurulum.ilk_yonetici` | Sistem işlemleri |
| `erisim.reddedildi` | Oturum açmış kullanıcının 403 alan isteği (yöntem + rota şablonu) |

Görüntüleme: `GET /api/v1/denetim` (kiracı yöneticisi yalnızca kendi firmasını, süper yönetici tümünü görür).
Süzgeçler: `baslangic`, `bitis`, `kullaniciId`, `isyeriId`, `islem` (nokta ile biterse önek, ör. `oturum.`),
`sonuc` (`Basarili`, `Basarisiz`, `Reddedildi`), `kiraciId` (yalnızca süper yönetici), `sayfa`, `boyut`.

### Özet zinciri

Her firmanın ve sistemin ayrı bir zinciri vardır. Kayıt eklenirken veritabanı tetikleyicisi sıra numarasını,
önceki kaydın özetini ve `sha256(önceki_özet || kayıt_içeriği)` özetini yazar; uygulama bu alanlara değer veremez.
Zincirin son durumu `audit_chain_heads` tablosundadır. Kayıtlar tablo sahibi için de değiştirilemez/silinemez
(tetikleyici); biri tetikleyiciyi kapatıp kaydı değiştirir veya silerse doğrulama bunu bulur.

- Elle doğrulama (süper yönetici): `POST /api/v1/yonetim/denetim/dogrula` → her zincir için kayıt sayısı,
  ilk bozuk sıra ve sorun türü (`ozet_uyusmuyor`, `onceki_ozet_uyusmuyor`, `sira_atlamasi`, `son_kayit_eksik`).
- Veritabanında: `SELECT * FROM audit_log_dogrula();` (süper yönetici bağlamında veya tablo sahibiyle).
- Worker her gün zinciri doğrular ve her zincirin **son özetini teknik loga yazar**. Bu loglar ayrı bir yerde
  (log arşivi, SIEM) saklanırsa, veritabanına tam yetkiyle erişen biri zinciri baştan hesaplasa bile eski
  özetlerle karşılaştırılarak fark edilir. Bozuk zincir `DENETİM ZİNCİRİ BOZUK` hata logu üretir; bu ifadeye
  alarm kurun.

## Teknik loglar

API ve Worker logları JSON satırları olarak standart çıktıya yazılır ve yazılmadan önce maskelenir:

- Adı şifre, parola, belirteç (token), TC kimlik, kullanıcı adı, bağlantı dizesi vb. olan alanlar `***` olur.
- Metin içinde: 11 haneli ve 0 ile başlamayan sayılar `[TC]`, `Password=…` / `"parola":"…"` değerleri,
  Bearer ve Vault belirteçleri, şifreli veri blokları (`dk1:…`, `vault:v1:…`) ve XML'deki şifre/kimlik öğeleri
  maskelenir. İstisna mesajları ve yığın izleri de dahildir.

Logları dosyaya veya başka bir hedefe yazmak için `Serilog:WriteTo` yapılandırmasında biçimleyici olarak
`Doruk.Infrastructure.Loglama.MaskeliJsonFormatter, Doruk.Infrastructure` kullanın; aksi hâlde istisna metinleri
maskelenmez.

## SGK çağrı logu (`sgk_call_logs`)

SGK servis çağrıları (P6 ile) sorun giderme için servis, işlem, süre, HTTP durumu, SGK hata kodu ve maskelenmiş
istek/yanıt ile yazılır. Firma yalnızca kendi kayıtlarını görür. Saklama süresi `Loglama__SgkCagriSaklamaGun`
(varsayılan 90 gün); süresi dolanları Worker'ın günlük bakımı siler (`Worker__BakimAraligiSaat`, varsayılan 24).
Birden fazla Worker çalışıyorsa bakım veritabanı kilidiyle yalnızca birinde çalışır.
