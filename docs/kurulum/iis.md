# Windows Server / IIS ile kurulum

API IIS altında in-process, Worker Windows Hizmeti olarak çalışır.

## Ön koşullar

- Windows Server 2019 veya üzeri, IIS
- [ASP.NET Core 10 Hosting Bundle](https://dotnet.microsoft.com/download/dotnet/10.0) (IIS kurulduktan sonra yüklenmeli)
- PostgreSQL 17 (aynı sunucuda veya ağda)

## Veritabanı ve roller

Uygulama iki ayrı rol kullanır. Bu ayrım kiracı izolasyonu için zorunludur: PostgreSQL süper kullanıcıları ve
tablo sahipleri satır düzeyi güvenliği (RLS) atlayabilir.

| Rol | Kullanım | Yetki |
| --- | --- | --- |
| `doruk` (tablo sahibi) | Yalnızca migration (`ConnectionStrings__DorukAdmin`) | Veritabanının sahibi, süper kullanıcı olması gerekmez |
| `doruk_app` | Uygulama ve Worker (`ConnectionStrings__Doruk`) | Süper kullanıcı değil, `NOBYPASSRLS`; tablo yetkileri migration ile verilir |

```sql
CREATE ROLE doruk LOGIN PASSWORD '...';
CREATE ROLE doruk_app LOGIN PASSWORD '...' NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE;
CREATE DATABASE doruk OWNER doruk;
```

API ilk açılışta `Veritabani__OtomatikMigration=true` ise migration'ları `DorukAdmin` bağlantısıyla uygular.
Elle uygulamak veya geri almak için: `dotnet ef database update [<migration>|0]` (bkz. README).

## API'yi yayınlama

```powershell
cd web; npm ci; npm run build; cd ..      # web arayüzü (Node.js 22)
dotnet publish src/Doruk.Api -c Release -p:PublishProfile=IIS
# çıktı: artifacts/iis/Doruk.Api/  (web.config ve wwwroot içindeki arayüz dahil)
```

Arayüz derlenmişse (`web/dist`) yayın sırasında `wwwroot` klasörüne kopyalanır; arayüz ve API aynı adresten sunulur
(`https://<sunucu>/`). Arayüz derlenmemişse yalnızca API yayınlanır.

1. Çıktıyı sunucuda örn. `C:\inetpub\doruk-api` klasörüne kopyalayın.
2. IIS'te yeni bir uygulama havuzu oluşturun: .NET CLR sürümü **Yönetilen kod yok**.
3. Siteyi bu havuza ve klasöre bağlayın, HTTPS bağlamasını sertifikayla ekleyin.
4. Bağlantı dizelerini **ortam değişkeni** olarak verin (dosyaya yazmayın). Uygulama havuzu için:

   ```powershell
   $appcmd = "$env:windir\system32\inetsrv\appcmd.exe"
   & $appcmd set config -section:system.applicationHost/applicationPools `
     "/+[name='doruk-api'].environmentVariables.[name='ConnectionStrings__Doruk',value='Host=...;Database=doruk;Username=doruk_app;Password=...']" /commit:apphost
   & $appcmd set config -section:system.applicationHost/applicationPools `
     "/+[name='doruk-api'].environmentVariables.[name='ConnectionStrings__DorukAdmin',value='Host=...;Database=doruk;Username=doruk;Password=...']" /commit:apphost
   & $appcmd set config -section:system.applicationHost/applicationPools `
     "/+[name='doruk-api'].environmentVariables.[name='Veritabani__OtomatikMigration',value='true']" /commit:apphost
   ```

   İlk kurulumda süper yönetici için `Kurulum__IlkYonetici__Eposta` ve `Kurulum__IlkYonetici__Parola`
   değişkenlerini de aynı yöntemle ekleyin; ilk girişte parola değiştirme ve TOTP kurulumu istenir.
   Hesap oluştuktan sonra parola değişkenini havuzdan silin.

5. `https://<sunucu>/health` adresinin `Healthy` döndüğünü kontrol edin.

## Worker'ı Windows Hizmeti olarak kurma

```powershell
dotnet publish src/Doruk.Worker -c Release -r win-x64 --self-contained false -o C:\doruk\worker
sc.exe create "DorukWorker" binPath= "C:\doruk\worker\Doruk.Worker.exe" start= delayed-auto
setx /M ConnectionStrings__Doruk "Host=...;Database=doruk;Username=doruk_app;Password=..."
sc.exe start DorukWorker
```

Worker günde bir denetim zincirini doğrular ve SGK çağrı loglarının saklama süresini (`Loglama__SgkCagriSaklamaGun`,
varsayılan 90) uygular. Logları dosyaya yazacaksanız maskeli biçimleyiciyi kullanın (bkz. [denetim.md](denetim.md)).

## Anahtar kasası (DPAPI)

API uygulama havuzuna `Kasa__Saglayici=Dpapi` ortam değişkenini ekleyin (yukarıdaki `appcmd` yöntemiyle).
DPAPI anahtarı sunucuya bağlıdır; sunucunun sistem durumu yedeğini düzenli alın. Ayrıntılar ve uyarılar:
[kasa.md](kasa.md).
