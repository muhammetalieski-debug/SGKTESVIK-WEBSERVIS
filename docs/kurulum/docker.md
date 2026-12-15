# Docker Compose ile kurulum

Tek sunucuda API, Worker ve PostgreSQL'i birlikte çalıştırır.

## Adımlar

1. Depoyu sunucuya alın.
2. Ortam dosyasını oluşturun ve güçlü bir veritabanı parolası verin:

   ```bash
   cp .env.example .env
   sed -i "s/^POSTGRES_PASSWORD=.*/POSTGRES_PASSWORD=$(openssl rand -hex 24)/" .env
   ```

3. Başlatın:

   ```bash
   docker compose up -d --build --wait
   curl http://localhost:8080/health
   ```

   Beklenen yanıt: `{"durum":"Healthy",...,"kontroller":{"postgresql":"Healthy"}}`

## Notlar

- PostgreSQL dışarıya port açmaz; yalnızca konteynerler arası ağdan erişilir. Veriler `pgdata` biriminde kalır.
- API konteyner içinde HTTP (8080) dinler. İnternete açılacaksa önüne TLS sonlandıran bir ters vekil (nginx, Caddy, IIS ARR) konmalı ve vekilin IP'si `Guvenlik__GuvenilenVekiller__0` ortam değişkeniyle bildirilmelidir.
- `/health/live` yalnızca sürecin ayakta olduğunu, `/health` veritabanı erişimini de denetler. Hata ayrıntısı yanıtta dönmez, loglara yazılır.
- Docker Hub erişimi kısıtlıysa `.env` içinde `POSTGRES_IMAGE` ile aynı resmî imajın başka bir aynası verilebilir.
- Loglar JSON biçiminde standart çıktıya yazılır: `docker compose logs -f api worker`.
