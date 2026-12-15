# Anahtar kasası

SGK kullanıcı adı ve şifreleri, TOTP gizli anahtarları ve oturum çerezi anahtarları veritabanında yalnızca
şifreli durur. Şifreleme **zarf şifreleme** ile yapılır:

| Katman | Nerede durur | Ne yapar |
| --- | --- | --- |
| Ana anahtar (KEK) | Kasada: Windows DPAPI veya HashiCorp Vault Transit | Veri anahtarlarını sarar; uygulamaya hiç gelmez (Vault) veya Windows tarafından korunur (DPAPI) |
| Firma veri anahtarı (DEK) | `data_keys` tablosunda, yalnızca **sarılı** hâlde | Her firma için ayrı; AES-256-GCM ile kayıtları şifreler |
| Şifreli kayıt | `workplace_sgk_credentials`, `user_tokens`, `data_protection_keys` | Firma + kayıt + alan adına bağlıdır; başka kayda kopyalanırsa çözülmez |

Veritabanı yedeği tek başına şifreleri açmaya yetmez; kasa da gerekir. Bunun tersi de geçerlidir:
**kasa kaybolursa şifreli veriler açılamaz** (aşağıdaki yedek notlarına bakın).

## Yapılandırma

| Ayar (ortam değişkeni) | Açıklama |
| --- | --- |
| `Kasa__Saglayici` | `Dpapi` (Windows/IIS), `Vault` (Linux/Docker). Geliştirmede `Yerel`. Veritabanı tanımlıyken boş bırakılırsa uygulama başlamaz. |
| `Kasa__OnbellekDakika` | Açılmış veri anahtarlarının bellekte tutulma süresi (varsayılan 10). SGK şifrelerinin düz hâli önbelleğe alınmaz. |
| `Kasa__Dpapi__Entropi` | DPAPI ek entropisi (varsayılan `Doruk.Kasa.v1`). Kurulumdan sonra değiştirmeyin. |
| `Kasa__Vault__Adres` | Örn. `https://vault.ornek.local:8200` |
| `Kasa__Vault__TransitYolu` | Varsayılan `transit` |
| `Kasa__Vault__AnahtarAdi` | Varsayılan `doruk-kek` |
| `Kasa__Vault__RoleId`, `Kasa__Vault__SecretId` | AppRole kimlik bilgileri (canlıda önerilen) |
| `Kasa__Vault__Token` | Doğrudan belirteç (yalnızca deneme) |
| `Kasa__Vault__AdAlani` | Vault Enterprise ad alanı (isteğe bağlı) |

`Kasa__Saglayici=Yerel` yalnızca `Development` ortamında kabul edilir; başka bir ortamda uygulama başlamaz.

## HashiCorp Vault (Linux / Docker)

Vault, Doruk'tan ayrı olarak kurulur ve yedeklenir (mühürleme/unseal ve yedek prosedürü Vault belgelerine göre).
Doruk için gereken tek şey bir Transit anahtarı ve yalnızca o anahtarı kullanabilen bir AppRole'dür:

```bash
vault secrets enable transit
vault write -f transit/keys/doruk-kek

vault policy write doruk - <<'HCL'
path "transit/encrypt/doruk-kek" { capabilities = ["update"] }
path "transit/decrypt/doruk-kek" { capabilities = ["update"] }
path "transit/rewrap/doruk-kek"  { capabilities = ["update"] }
HCL

vault auth enable approle
vault write auth/approle/role/doruk token_policies=doruk token_ttl=1h token_max_ttl=4h
vault read  auth/approle/role/doruk/role-id          # → VAULT_ROLE_ID
vault write -f auth/approle/role/doruk/secret-id     # → VAULT_SECRET_ID
```

Doruk Transit anahtarını silemez veya dışa aktaramaz; yalnızca sarma/açma yapabilir.
Ana anahtarı yenilemek için `vault write -f transit/keys/doruk-kek/rotate`, ardından Doruk'ta anahtar yenileme
(aşağıda) çalıştırılır.

## Windows DPAPI (IIS)

`Kasa__Saglayici=Dpapi` ile ana anahtar Windows'un makine kapsamlı DPAPI anahtarıdır; ek kurulum gerekmez.

> **Önemli:** DPAPI anahtarı o makineye bağlıdır. Sunucu sıfırdan kurulursa veya uygulama başka bir sunucuya
> taşınırsa veri anahtarları açılamaz: SGK şifreleri yeniden girilir, kullanıcılar TOTP'yi yeniden kurar ve
> açık oturumlar kapanır. Bunu önlemek için sunucunun **sistem durumu (system state) yedeği** düzenli alınmalıdır.
> Birden fazla sunucu veya kolay taşıma gerekiyorsa Vault tercih edilmelidir.

## Anahtar yenileme

Süper yönetici `POST /api/v1/yonetim/kasa/anahtar-yenile` çağrısıyla:

1. Her firma ve sistem için yeni veri anahtarı sürümü oluşturur,
2. SGK kimlik bilgilerini ve kullanıcı belirteçlerini yeni sürümle yeniden şifreler,
3. Tüm veri anahtarlarını kasanın güncel ana anahtarıyla yeniden sarar (Vault'ta `rewrap`).

Eski sürümler silinmez (oturum anahtarları ve başka sunucuların önbelleğindeki anahtar okunmaya devam eder).
İşlem denetim kaydına (`audit_log`, `kasa.anahtar_yenile`) yazılır.

## Geliştirme

```bash
export ConnectionStrings__Doruk="Host=localhost;Database=doruk;Username=doruk_app;Password=..."
export Kasa__Saglayici=Yerel
export Kasa__Yerel__Anahtar="$(openssl rand -base64 32)"   # aynı veritabanıyla hep aynı anahtarı kullanın
```

Vault'u yerelde denemek için: `deploy/ci/vault-dev.sh 127.0.0.1:8200` (bellekte çalışan dev modu; canlıda kullanılmaz).
