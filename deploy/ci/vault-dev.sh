#!/usr/bin/env bash
# YALNIZCA CI ve yerel test: HashiCorp Vault'u geliştirme (dev) modunda başlatır, Transit motorunu açar ve
# doruk-kek anahtarını oluşturur. Dev modu bellekte çalışır ve mühürsüzdür; canlıda KULLANILMAZ.
# Kullanım: deploy/ci/vault-dev.sh <dinleme-adresi>   (örn. 127.0.0.1:8200 veya 0.0.0.0:8200)
# Çıktı: VAULT_ADDR ve VAULT_TOKEN, $GITHUB_ENV varsa oraya da yazılır.
set -euo pipefail

SURUM="2.2.2"
SHA256="5700edf139113609962fe371af7d2a53de8ecb720d545dc39b43de204515d3c4"
DINLE="${1:-127.0.0.1:8200}"
DIZIN="${RUNNER_TEMP:-/tmp}/vault"

mkdir -p "$DIZIN"
curl -fsSLo "$DIZIN/vault.zip" "https://releases.hashicorp.com/vault/${SURUM}/vault_${SURUM}_linux_amd64.zip"
echo "${SHA256}  $DIZIN/vault.zip" | sha256sum -c -
unzip -oq "$DIZIN/vault.zip" -d "$DIZIN"

TOKEN="$(openssl rand -hex 16)"
nohup "$DIZIN/vault" server -dev -dev-root-token-id="$TOKEN" -dev-listen-address="$DINLE" > "$DIZIN/vault.log" 2>&1 &

ADRES="http://127.0.0.1:${DINLE##*:}"
for _ in $(seq 1 30); do
  curl -fs "$ADRES/v1/sys/health" > /dev/null && break
  sleep 1
done

curl -fsS -H "X-Vault-Token: $TOKEN" -X POST -d '{"type":"transit"}' "$ADRES/v1/sys/mounts/transit" > /dev/null
curl -fsS -H "X-Vault-Token: $TOKEN" -X POST "$ADRES/v1/transit/keys/doruk-kek" > /dev/null

echo "Vault ${SURUM} dev modunda hazır: $ADRES"
if [[ -n "${GITHUB_ENV:-}" ]]; then
  echo "::add-mask::$TOKEN"
  { echo "VAULT_ADDR=$ADRES"; echo "VAULT_TOKEN=$TOKEN"; } >> "$GITHUB_ENV"
else
  echo "VAULT_ADDR=$ADRES"
  echo "VAULT_TOKEN=$TOKEN"
fi
