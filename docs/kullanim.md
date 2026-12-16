# Kullanım kılavuzu (hızlı sürüm)

Arayüz, API ile aynı adresten açılır (ör. `http://localhost:8080/`). Tüm ekranlarda şu uyarı bulunur:
"Teşvik sonuçları ön değerlendirmedir, mali müşavir onayıyla kesinleştirilmelidir."

## İlk kurulum

1. **Süper yönetici** ile giriş yapın (kurulumda verilen e-posta ve geçici parola). İlk girişte parolayı
   değiştirip iki aşamalı doğrulamayı (Google / Microsoft Authenticator, "anahtar gir") kurarsınız.
2. **Kullanıcılar** ekranında bir **firma** oluşturun (ör. mali müşavirlik büronuz) ve ona
   **Firma yöneticisi** rolünde bir kullanıcı ekleyin. Süper yönetici firma verisini görmez.
3. Çıkış yapıp firma yöneticisiyle giriş yapın; ilk girişte parolasını değiştirir.

## Kullanıcıyı düzeltme, parola ve iki aşamalı doğrulama sıfırlama

**Kullanıcılar** ekranında kullanıcının satırındaki **Düzenle** ile (süper yönetici önce firmayı seçer):

- Ad soyad, e-posta (giriş adı), rol ve hesabın etkinliği değiştirilir.
- **Parolayı sıfırla**: yeni geçici parola verilir; hesap kilitliyse açılır, açık oturumlar kapanır ve kullanıcı
  ilk girişte kendi parolasını belirler.
- **İki aşamalı doğrulamayı sıfırla**: telefon değiştiyse veya doğrulayıcı kaydı silindiyse kullanılır;
  kullanıcı bir sonraki girişte yeniden kurar.

Kişi kendi hesabında bu sıfırlamaları yapamaz; başka bir yönetici yapar. Yeni kullanıcı eklerken geçici
parola iki kez sorulur.

## İşyerlerini ve şifreleri yükleme

**Excel'den yükle** ekranında şablonu indirin, doldurun, önizleyin ve kaydedin. Ayrıntılar:
[kurulum/toplu-ice-aktarma.md](kurulum/toplu-ice-aktarma.md). Tek işyerinin bilgilerini **İşyerleri**
ekranındaki **Bilgileri gir** düğmesiyle de değiştirebilirsiniz. Kayıtlı şifreler hiçbir ekranda gösterilmez;
yalnızca hangi alanların dolu olduğu görünür.

## Vizite sorgusu

- **İşyerleri → Bağlantıyı dene**: tek işyerinde yalnızca giriş dener (dakikada bir).
- **Vizite raporları → Tüm işyerlerini sorgula**: kullanıcı kodu, ek kod ve işyeri şifresi dolu tüm işyerleri için
  Vizite'den açık raporlar okunur (aynı anda 3 işyeri). İlerleme ekranda görünür; sayfadan çıkabilirsiniz.
- Yalnızca **okuma** yapılır; SGK'da hiçbir rapor onaylanmaz veya kapatılmaz.
- Arka arkaya iki hatalı şifre alan işyeri, SGK hesabının kilitlenmemesi için şifresi değiştirilene kadar
  sorgulanmaz ("Durduruldu").
- Vizite'de artık görünmeyen (kapanmış) raporlar bir sonraki sorguda listeden kalkar. SGK bir işyeri için en
  fazla 100 açık rapor döndürür; sınıra ulaşan işyerleri ekranda belirtilir.

## Ana sayfa

İşyeri ve giriş bilgisi sayıları, Vizite bağlantı durumu, açık rapor ve yaklaşan işbaşı kontrolü sayıları,
son toplu sorgunun özeti, hata ve vaka türü dağılımı. Kartlara tıklayınca ilgili liste filtrelenmiş açılır.
Teşvik kartı, İşveren Sistemi bağlantısı eklendiğinde dolacaktır.
