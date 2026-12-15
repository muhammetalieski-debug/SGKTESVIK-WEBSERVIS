# DORUK SGK Enterprise

Çok kiracılı SGK teşvik ve vizite platformu: web arayüzü ve dış sistemler için REST API (`/api/v1`).

> Teşvik sonuçları ön değerlendirmedir, mali müşavir onayıyla kesinleştirilmelidir.

Bu depoda ayrıca bağımsız bir Python uygulaması olan **Teşvik Bulucu** da bulunur (`app/`, kök `Dockerfile`); ayrıntıları en alttaki bölümdedir. DORUK kodu `src/`, `web/`, `tests/Doruk.*` ve `deploy/` altındadır.

## Durum

- Faz 1 / P1: çözüm iskeleti, sağlık uç noktası, Docker Compose, IIS yayın profili ve CI.
- Faz 1 / P2: Kiracı → Şirket → İşyeri yapısı, 26 haneli sicil no ayrıştırma, EF Core migration'ları, uygulama filtresi + PostgreSQL RLS ile kiracı izolasyonu.
- Faz 1 / P4: SGK şifre kasası. İşyeri SGK kullanıcı adı ve şifreleri, TOTP anahtarları ve oturum anahtarları zarf şifrelemeyle (AES-256-GCM, firma veri anahtarı, Windows DPAPI veya HashiCorp Vault) saklanır; şifreler API'den hiç dönmez; değişiklikler değiştirilemez denetim kaydına (`audit_log`) yazılır. Bkz. [docs/kurulum/kasa.md](docs/kurulum/kasa.md).
- Faz 1 / P5: Denetim kaydı ve teknik log. Giriş, kullanıcı/yetki, yapı, kasa ve reddedilen erişimler kim/ne zaman/hangi işyeri/sonuç ve IP ile `audit_log`'a yazılır; kayıtlar firma başına özet zinciriyle (SHA-256, veritabanı tetikleyicisi) birbirine bağlanır ve doğrulanabilir; teknik loglarda şifre, TC kimlik no ve belirteçler otomatik maskelenir; SGK çağrı logu 90 gün saklanır. Bkz. [docs/kurulum/denetim.md](docs/kurulum/denetim.md).
- Faz 1 / P6a: SGK bağlantı testi altyapısı. `POST /api/v1/isyerleri/{id}/baglanti-testi` kasadaki bilgilerle yalnızca giriş dener (SORGU yetkisi); dakikada bir test, arka arkaya iki hatalı şifreden sonra bilgiler değişene kadar durur; sonuç kasa kaydına, SGK çağrı loguna ve denetim kaydına yazılır, hatalarda uygulama içi bildirim gider. Gerçek SGK istemcileri P6b/P6c'de eklenir. Bkz. [docs/kurulum/sgk-baglanti.md](docs/kurulum/sgk-baglanti.md).
- Hızlı sürüm: Excel/CSV'den toplu işyeri ve SGK giriş bilgisi yükleme, toplu Vizite açık rapor sorgusu (yalnızca okuma, Worker kuyruğu) ve web arayüzü (ana sayfa göstergeleri, işyerleri, Vizite raporları, kullanıcılar). Arayüz API ile aynı adresten sunulur. Bkz. [docs/kullanim.md](docs/kullanim.md).
- Faz 1 / P3: Kullanıcı girişi (çerez oturumu, CSRF başlığı, TOTP iki aşamalı doğrulama, parola politikası, hesap kilitleme), roller (SuperYonetici, KiraciYoneticisi, Uzman, Onaylayici, Goruntuleyici), işyeri bazlı SORGU/YAZMA/ONAY yetkileri ve kullanıcı yönetimi API'si. Kullanıcı tabloları da RLS ile kiracıya bağlıdır.

## Yapı

| Klasör | İçerik |
| --- | --- |
| `src/Doruk.Api` | ASP.NET Core REST API, OpenAPI, sağlık uçları |
| `src/Doruk.Worker` | Arka plan işleri (Docker'da konsol, Windows'ta Windows Hizmeti) |
| `src/Doruk.Application` | Kullanım senaryoları, yetki kontrolleri |
| `src/Doruk.Domain` | Alan modeli; hiçbir altyapı paketine bağımlı değildir |
| `src/Doruk.RuleEngine` | Veriden okunan teşvik kuralları (Faz 4) |
| `src/Doruk.Integration.Sgk` | SGK istemcileri ve kullanıcı destekli oturum (Faz 1 / P6) |
| `src/Doruk.Infrastructure` | PostgreSQL, kasa, e-posta, denetim kaydı |
| `web/` | React + TypeScript (Vite) arayüz |
| `tests/Doruk.*` | Birim, API, PostgreSQL entegrasyon (kiracı izolasyonu / RLS) ve katman bağımlılık testleri |
| `deploy/docker/` | API ve Worker Dockerfile'ları |

Katman kuralları `tests/Doruk.ArchitectureTests` ile CI'da zorlanır.

## Geliştirme

Gerekenler: .NET SDK 10, Node.js 22, (isteğe bağlı) Docker.

```bash
dotnet test Doruk.slnx                 # derle + test
dotnet run --project src/Doruk.Api     # http://localhost:5120/health, /openapi/v1.json
cd web && npm install && npm run dev   # http://localhost:5173 (API'ye vekil)
```

Arayüzü API'den sunmak için `cd web && npm run build` çıktısını `src/Doruk.Api/wwwroot/` altına kopyalayın
(Docker imajı ve `dotnet publish` bunu kendisi yapar).

Veritabanı bağlantısı tanımlı değilse API veritabanı olmadan açılır ve sağlık kontrolü yalnızca süreci denetler.
Veritabanıyla çalışırken anahtar kasası da gerekir; geliştirmede `Kasa__Saglayici=Yerel` (bkz. [docs/kurulum/kasa.md](docs/kurulum/kasa.md)).

Kasa testleri: Vault testleri `DORUK_TEST_VAULT_ADDR` ve `DORUK_TEST_VAULT_TOKEN` tanımlıyken, DPAPI testi yalnızca Windows'ta çalışır (CI'da ikisi de koşar).

Entegrasyon testleri gerçek PostgreSQL ister; her çalıştırmada geçici bir veritabanı açıp siler:

```bash
export DORUK_TEST_PG_ADMIN="Host=localhost;Username=postgres;Password=..."   # CREATEDB + CREATEROLE yetkili rol
dotnet test tests/Doruk.IntegrationTests
```

Migration işlemleri (`dotnet tool install -g dotnet-ef`):

```bash
export ConnectionStrings__DorukAdmin="Host=localhost;Database=doruk;Username=doruk;Password=..."
dotnet ef migrations add <Ad> -p src/Doruk.Infrastructure -s src/Doruk.Infrastructure -o Persistence/Migrations
dotnet ef database update -p src/Doruk.Infrastructure -s src/Doruk.Infrastructure        # uygula
dotnet ef database update 0 -p src/Doruk.Infrastructure -s src/Doruk.Infrastructure      # tamamen geri al
```

## Kurulum

- Tek Windows bilgisayar (hazır paket, PostgreSQL + Windows hizmetleri, DPAPI): [deploy/windows/BENIOKU.txt](deploy/windows/BENIOKU.txt), paket "Windows paketi" iş akışıyla üretilir
- Docker Compose: [docs/kurulum/docker.md](docs/kurulum/docker.md)
- Anahtar kasası (Vault / DPAPI): [docs/kurulum/kasa.md](docs/kurulum/kasa.md)
- Windows Server / IIS: [docs/kurulum/iis.md](docs/kurulum/iis.md)
- Denetim kaydı, log maskeleme ve saklama: [docs/kurulum/denetim.md](docs/kurulum/denetim.md)
- SGK bağlantı testi ve ayarları: [docs/kurulum/sgk-baglanti.md](docs/kurulum/sgk-baglanti.md)
- Toplu işyeri ve şifre içe aktarma: [docs/kurulum/toplu-ice-aktarma.md](docs/kurulum/toplu-ice-aktarma.md)

## Güvenlik kuralları

- Gerçek SGK şifresi, TC kimlik numarası veya personel verisi depoya, testlere ve loglara girmez. Test verisi sahte TC ve isimlerle hazırlanır.
- Gizli bilgiler `.env`, ortam değişkeni veya anahtar kasasında tutulur; `.env` depoya girmez. CI'da gitleaks taraması çalışır.
- SGK'ya veri gönderen (YAZMA) hiçbir işlem, ilgili SORGU işlemi canlıda doğrulanmadan ve önizleme + onay akışı olmadan eklenmez.

---

## Teşvik Bulucu – Devlet Destek ve Hibe Eşleştirme

Firmanızın bilgilerini (başvuran tipi, il, sektör, çalışan sayısı, ciro, kuruluş tarihi, ihtiyaçlar)
alıp KOSGEB, TÜBİTAK, Sanayi ve Teknoloji Bakanlığı, Ticaret Bakanlığı, İŞKUR/SGK, TKDK ve
kalkınma ajansı desteklerinden uygun olanları **puanlı ve gerekçeli** listeleyen Python web uygulaması.

- Tarayıcı arayüzü: `http://127.0.0.1:8000/`
![Ekran görüntüsü](docs/ekran-goruntusu.png)

- REST API ve otomatik belge (Swagger): `http://127.0.0.1:8000/docs`

### Kurulum

```bash
python -m venv .venv && source .venv/bin/activate   # Windows: .venv\Scripts\activate
pip install -r requirements.txt
uvicorn app.main:app --reload
```

Docker ile:

```bash
docker build -t tesvik-bulucu . && docker run -p 8000:8000 tesvik-bulucu
```

### API

| Yöntem | Yol | Açıklama |
|---|---|---|
| POST | `/api/eslestir` | Firma profiline göre uygun programlar ve elenenlerin nedenleri |
| GET | `/api/programlar?kurum=&ihtiyac=&ara=` | Program listesi ve filtreleme |
| GET | `/api/programlar/{id}` | Program detayı |
| GET | `/api/secenekler` | İller, sektörler, ihtiyaçlar, KOBİ eşikleri |
| GET | `/api/kalkinma-ajanslari` | 26 kalkınma ajansı ve illeri |
| GET | `/health` | Sağlık kontrolü |

Örnek istek:

```bash
curl -X POST localhost:8000/api/eslestir -H "Content-Type: application/json" -d '{
  "basvuran_tipi": "limited", "il": "Konya", "sektor": "imalat",
  "calisan_sayisi": 12, "yillik_ciro_tl": 20000000, "kurulus_tarihi": "2025-03-01",
  "ihtiyaclar": ["dijital", "makine"], "kosgeb_kaydi": true }'
```

### Nasıl çalışır

`app/matcher.py` kural tabanlıdır:
1. **Sert kriterler** (başvuran tipi, sektör, il, işletme yaşı, KOBİ olma, çalışan sayısı, ihracat, asgari yatırım)
   sağlanmazsa program elenir ve nedeni yazılır.
2. Kalan programlar seçilen ihtiyaçlarla örtüşmeye göre **0-100 arası puanlanır**; eksik bilgi veya
   ön koşullar (ör. KOSGEB kaydı) uyarı olarak gösterilir.

### Veriyi güncelleme

Programlar `app/data/programlar.json` dosyasındadır; yeni program eklemek veya şartları güncellemek için
yalnızca bu dosyayı düzenleyip uygulamayı yeniden başlatın. KOBİ eşiği `app/referans.py` içindedir.

### Testler

```bash
pip install -r requirements-dev.txt && pytest
```

### Önemli uyarı

Sonuçlar ön değerlendirmedir, resmî uygunluk kararı değildir. Destek tutarları, şartlar ve çağrı
tarihleri sık değişir; başvurmadan önce programın resmî sayfasını kontrol edin.
