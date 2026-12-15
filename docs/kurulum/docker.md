# Docker Compose ile kurulum

Tek sunucuda API, Worker ve PostgreSQL'i birlikte çalıştırır.

## Adımlar

1. Depoyu sunucuya alın.
2. Ortam dosyasını oluşturun ve iki ayrı güçlü parola verin (tablo sahibi ve uygulama rolü):

   ```bash
   cp .env.example .env
   sed -i "s/^POSTGRES_PASSWORD=.*/POSTGRES_PASSWORD=$(openssl rand -hex 24)/" .env
   sed -i "s/^POSTGRES_APP_PASSWORD=.*/POSTGRES_APP_PASSWORD=$(openssl rand -hex 24)/" .env
   ```

3. Anahtar kasasını tanımlayın: `.env` içinde `KASA_SAGLAYICI=Vault`, `VAULT_ADRES` ve AppRole bilgileri
   (`VAULT_ROLE_ID`, `VAULT_SECRET_ID`). Vault'un hazırlanması: [kasa.md](kasa.md). Kasa tanımlı değilse API başlamaz.

4. İlk süper yöneticiyi `.env` içinde verin (`DORUK_ILK_YONETICI_EPOSTA`, `DORUK_ILK_YONETICI_PAROLA`).
   Parola en az 12 karakter olmalı; büyük/küçük harf ve rakam içermelidir. Bu hesap yalnızca hiç süper yönetici
   yokken oluşturulur. İlk girişte parolanın değiştirilmesi ve TOTP (Google/Microsoft Authenticator) kurulumu istenir.
   Kurulumdan sonra parolayı `.env` dosyasından silin.

5. Başlatın:

   ```bash
   docker compose up -d --build --wait
   curl http://localhost:8080/health
   ```

   Beklenen yanıt: `{"durum":"Healthy",...,"kontroller":{"postgresql":"Healthy"}}`

## Notlar

- Uygulama `doruk_app` rolüyle bağlanır (süper kullanıcı değil, RLS'ye tabi). Bu rol veritabanı ilk oluşturulurken
  `deploy/docker/postgres-init/` betiğiyle açılır. Tablo sahibi `doruk` yalnızca API açılışındaki migration için kullanılır.
- `pgdata` birimi P2'den önce oluşturulduysa betik çalışmaz; bir kez elle çalıştırın:
  `docker compose exec postgres psql -U doruk -d doruk -c "CREATE ROLE doruk_app LOGIN PASSWORD '<POSTGRES_APP_PASSWORD>' NOSUPERUSER NOBYPASSRLS"`

- PostgreSQL dışarıya port açmaz; yalnızca konteynerler arası ağdan erişilir. Veriler `pgdata` biriminde kalır.
- API konteyner içinde HTTP (8080) dinler. İnternete açılacaksa önüne TLS sonlandıran bir ters vekil (nginx, Caddy, IIS ARR) konmalı ve vekilin IP'si `Guvenlik__GuvenilenVekiller__0` ortam değişkeniyle bildirilmelidir.
- `/health/live` yalnızca sürecin ayakta olduğunu, `/health` veritabanı erişimini de denetler. Hata ayrıntısı yanıtta dönmez, loglara yazılır.
- Docker Hub erişimi kısıtlıysa `.env` içinde `POSTGRES_IMAGE` ile aynı resmî imajın başka bir aynası verilebilir.
- Oturum çerezi `Secure` işaretlidir; tarayıcıdan giriş için HTTPS (ters vekil) gerekir. Yalnızca `localhost` istisnadır.
- Durum değiştiren her `/api` ve `/auth` isteği `X-Doruk-Istek: 1` başlığını taşımalıdır (CSRF koruması).
- Loglar JSON biçiminde standart çıktıya yazılır: `docker compose logs -f api worker`. Şifre, TC kimlik numarası ve belirteçler yazılmadan önce maskelenir; Worker her gün denetim zincirini doğrular ve SGK çağrı loglarının saklama süresini uygular (bkz. [denetim.md](denetim.md)).
