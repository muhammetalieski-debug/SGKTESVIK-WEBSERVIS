# Windows Server / IIS ile kurulum

API IIS altında in-process, Worker Windows Hizmeti olarak çalışır.

## Ön koşullar

- Windows Server 2019 veya üzeri, IIS
- [ASP.NET Core 10 Hosting Bundle](https://dotnet.microsoft.com/download/dotnet/10.0) (IIS kurulduktan sonra yüklenmeli)
- PostgreSQL 17 (aynı sunucuda veya ağda)

## API'yi yayınlama

```powershell
dotnet publish src/Doruk.Api -c Release -p:PublishProfile=IIS
# çıktı: artifacts/iis/Doruk.Api/  (web.config dahil)
```

1. Çıktıyı sunucuda örn. `C:\inetpub\doruk-api` klasörüne kopyalayın.
2. IIS'te yeni bir uygulama havuzu oluşturun: .NET CLR sürümü **Yönetilen kod yok**.
3. Siteyi bu havuza ve klasöre bağlayın, HTTPS bağlamasını sertifikayla ekleyin.
4. Bağlantı dizesini **ortam değişkeni** olarak verin (dosyaya yazmayın). Uygulama havuzu kimliği için:

   ```powershell
   & "$env:windir\system32\inetsrv\appcmd.exe" set config -section:system.applicationHost/applicationPools `
     "/[name='doruk-api'].environmentVariables.[name='ConnectionStrings__Doruk',value='Host=...;Database=doruk;Username=doruk;Password=...']" /commit:apphost
   ```

5. `https://<sunucu>/health` adresinin `Healthy` döndüğünü kontrol edin.

## Worker'ı Windows Hizmeti olarak kurma

```powershell
dotnet publish src/Doruk.Worker -c Release -r win-x64 --self-contained false -o C:\doruk\worker
sc.exe create "DorukWorker" binPath= "C:\doruk\worker\Doruk.Worker.exe" start= delayed-auto
setx /M ConnectionStrings__Doruk "Host=...;Database=doruk;Username=doruk;Password=..."
sc.exe start DorukWorker
```

Not: Anahtar kasası (DPAPI) yapılandırması Faz 1 / P4 ile bu belgeye eklenecek.
