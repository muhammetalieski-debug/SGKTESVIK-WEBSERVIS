#!/bin/sh
# Veritabanı ilk kez oluşturulurken çalışır (PostgreSQL resmî imajı, docker-entrypoint-initdb.d).
# Uygulamanın bağlandığı rol: süper kullanıcı değil, RLS'yi atlayamaz. Tablolar ve yetkiler migration ile gelir.
set -eu

if [ -z "${POSTGRES_APP_PASSWORD:-}" ]; then
  echo "POSTGRES_APP_PASSWORD tanımlı değil" >&2
  exit 1
fi

psql -v ON_ERROR_STOP=1 -v app_parola="$POSTGRES_APP_PASSWORD" --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<'EOSQL'
CREATE ROLE doruk_app LOGIN PASSWORD :'app_parola' NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE;
EOSQL
