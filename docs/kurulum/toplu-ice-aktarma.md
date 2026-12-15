# İşyerlerini ve SGK bilgilerini toplu içe aktarma

Yalnızca kiracı yöneticisi kullanabilir.

1. Şablonu indirin: `GET /api/v1/ice-aktarma/isyerleri/sablon` (Excel'de açılan CSV).
2. Her işyeri için bir satır doldurun:

| Sütun | Zorunlu | Not |
|---|---|---|
| Şirket Unvanı | Yeni şirkette | Şirket vergi numarasıyla bulunur. |
| Vergi No | Evet | 10 (VKN) veya 11 (TCKN) hane. |
| İşyeri Sicil No | Evet | 26 hane. **Excel'de sütunu "Metin" biçimine alın**, yoksa numara bilimsel gösterime (5,2E+25) döner. |
| İşyeri Unvanı | Yeni işyerinde | |
| Kullanıcı Kodu | Hayır | SGK kullanıcı adı (11 hane). |
| Ek Kod | Hayır | Vizite girişinde "işyeri kodu" olarak kullanılır. |
| İşyeri Şifresi | Hayır | Vizite girişinde kullanılır. |
| Sistem Şifresi | Hayır | İşveren Sistemi için. |

3. Dosyayı (.xlsx veya .csv, en fazla 5 MB) `POST /api/v1/ice-aktarma/isyerleri` ile `dosya` alanında gönderin.
   Önce `kaydet=false` (varsayılan) ile önizleyin; satır satır hatalar döner. Hata yoksa `kaydet=true` ile kaydedin.
   Bir satırda bile hata varsa hiçbir şey kaydedilmez.

Kurallar:
- Kayıtlı işyerinde yalnızca dolu bırakılan giriş bilgileri güncellenir; boş hücre mevcut değeri silmez.
- Dosya sunucuda saklanmaz. Şifreler okunur okunmaz kasada şifrelenir ve yanıtta hiç dönmez. Denetim kaydına
  (`isyeri.ice_aktar`) yalnızca sayılar yazılır.
- **İçe aktarmadan sonra şifre içeren Excel dosyasını bilgisayarınızdan silin.**
