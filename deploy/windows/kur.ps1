<#
.SYNOPSIS
    DORUK SGK'yı tek bir Windows bilgisayarına kurar veya günceller (PostgreSQL + iki Windows hizmeti).

.DESCRIPTION
    Paket klasöründen (api\, worker\ ve bu betik) yönetici olarak çalıştırılır. Yaptıkları:
      1. PostgreSQL 17 yoksa winget ile kurar (süper kullanıcı parolası rastgele üretilir).
      2. doruk (tablo sahibi) ve doruk_app (uygulama, RLS'ye tabi) rollerini ve doruk veritabanını oluşturur.
      3. Uygulamayı <Hedef>\app altına kopyalar; ayarları yalnızca SYSTEM ve Administrators'ın okuyabildiği
         appsettings.Production.json dosyalarına yazar. SGK şifreleri Windows DPAPI kasasıyla şifrelenir.
      4. "Doruk Api" ve "Doruk Worker" Windows hizmetlerini kurar ve başlatır. Program yalnızca bu bilgisayardan,
         http://localhost:<Port> adresinden açılır.
      5. İlk kurulumda süper yönetici oluşturur; geçici parolası yalnızca masaüstündeki DORUK-ilk-giris.txt
         dosyasına yazılır (ekrana yazılmaz). İlk girişte değiştirilmesi zorunludur.

    Yeniden çalıştırmak güvenlidir: mevcut veritabanı ve ayarlar korunur, yalnızca uygulama dosyaları güncellenir.

    ÖNEMLİ: SGK şifreleri bu bilgisayarın DPAPI anahtarıyla korunur. Windows sıfırdan kurulursa şifreler çözülemez;
    Excel dosyasından yeniden yüklemeniz gerekir.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\kur.ps1 -YoneticiEposta ornek@firma.com
#>
param(
    [string]$YoneticiEposta,
    [string]$Hedef = 'C:\DORUK',
    [int]$Port = 8080,
    # PostgreSQL bu betikten önce kurulmuşsa süper kullanıcı (postgres) parolası.
    [string]$PostgresParolasi,
    [switch]$ViziteKapali
)

$ErrorActionPreference = 'Stop'
$yeniPostgres = $false
$paket = $PSScriptRoot
$gizliKlasor = Join-Path $Hedef 'gizli'
$ayarDosyasi = Join-Path $gizliKlasor 'kurulum.json'

function Adim($m) { Write-Host "==> $m" -ForegroundColor Cyan }

function RastgeleParola([int]$uzunluk = 28) {
    $kume = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789'.ToCharArray()
    $bayt = New-Object byte[] $uzunluk
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bayt)
    # Parola politikası: büyük, küçük harf ve rakam içermeli.
    'Dk7' + (-join ($bayt | ForEach-Object { $kume[$_ % $kume.Length] }))
}

# Yalnızca SYSTEM ve Administrators. Klasörde devralma bayrakları (OI)(CI) kullanılır; dosyada kullanılamaz.
function YalnizYoneticiler($yol) {
    $bayrak = if (Test-Path $yol -PathType Container) { '(OI)(CI)' } else { '' }
    & icacls $yol /inheritance:r /grant:r "*S-1-5-18:${bayrak}F" "*S-1-5-32-544:${bayrak}F" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Dosya izinleri ayarlanamadı: $yol" }
}

function GizliYaz($yol, $icerik) {
    $klasor = Split-Path $yol
    if (-not (Test-Path $klasor)) { New-Item -ItemType Directory -Path $klasor | Out-Null }
    if (Test-Path $yol) {
        # Önceki (hatalı izinli) kurulumdan kalan dosya: sahipliği al, izinleri sıfırla.
        & takeown /f $yol /a | Out-Null
        & icacls $yol /reset | Out-Null
    }
    [IO.File]::WriteAllText($yol, $icerik, (New-Object Text.UTF8Encoding $false))
    YalnizYoneticiler $yol
}

# ---- 0. Ön kontroller ----
while ($YoneticiEposta -notmatch '^[^@\s]+@[^@\s]+\.[^@\s]+$') {
    if ($YoneticiEposta) { Write-Host "'$YoneticiEposta' geçerli bir e-posta adresi değil (ör. ad@firma.com)." -ForegroundColor Yellow }
    $YoneticiEposta = Read-Host 'Yönetici e-posta adresi (ör. ad@firma.com)'
}
$yonetici = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $yonetici) { throw 'Bu betik yönetici olarak çalıştırılmalıdır (PowerShell''i "Yönetici olarak çalıştır").' }
foreach ($k in 'api\Doruk.Api.exe', 'worker\Doruk.Worker.exe') {
    if (-not (Test-Path (Join-Path $paket $k))) { throw "Paket eksik: $k bulunamadı. Betiği paket klasöründen çalıştırın." }
}

New-Item -ItemType Directory -Force -Path $Hedef, $gizliKlasor, (Join-Path $Hedef 'loglar') | Out-Null
YalnizYoneticiler $gizliKlasor

# Önceki kurulumun parolaları (yeniden çalıştırmada korunur).
if (Test-Path $ayarDosyasi) {
    # Önceki sürümün bozuk izinle bıraktığı dosya okunabilir hâle getirilir.
    & takeown /f $ayarDosyasi /a | Out-Null
    & icacls $ayarDosyasi /reset | Out-Null
    YalnizYoneticiler $ayarDosyasi
}
$ayar = if (Test-Path $ayarDosyasi) { Get-Content $ayarDosyasi -Raw | ConvertFrom-Json } else { $null }
$ilkKurulum = $null -eq $ayar
if ($ilkKurulum) {
    $ayar = [pscustomobject]@{ PostgresParolasi = $PostgresParolasi; SahipParolasi = (RastgeleParola); UygulamaParolasi = (RastgeleParola) }
}
elseif ($PostgresParolasi) { $ayar.PostgresParolasi = $PostgresParolasi }

# ---- 1. PostgreSQL ----
function PsqlBul { Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\psql.exe' -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1 }
function PostgresHizmeti { Get-Service 'postgresql*' -ErrorAction SilentlyContinue | Select-Object -First 1 }

Adim 'PostgreSQL denetleniyor'
$psql = PsqlBul
if (-not $psql) {
    if (-not (Get-Command winget -ErrorAction SilentlyContinue)) { throw 'winget bulunamadı. PostgreSQL 17''yi elle kurup betiği -PostgresParolasi ile çalıştırın.' }
    $ayar.PostgresParolasi = RastgeleParola
    GizliYaz $ayarDosyasi ($ayar | ConvertTo-Json)
    Adim 'PostgreSQL 17 kuruluyor (birkaç dakika sürebilir)'
    # Türkçe Windows'ta varsayılan yerel ayar adı ("Turkish_Türkiye.1254") ASCII dışı karakter içerdiği için
    # PostgreSQL'in veritabanı oluşturma adımı başarısız olur; ASCII "tr-TR" verilir.
    & winget install -e --id PostgreSQL.PostgreSQL.17 --silent --accept-package-agreements --accept-source-agreements `
        --override "--mode unattended --unattendedmodeui none --superpassword $($ayar.PostgresParolasi) --serverport 5432 --locale tr-TR --disable-components pgAdmin,stackbuilder"
    $psql = PsqlBul
    if (-not $psql) { throw 'PostgreSQL kurulamadı. winget çıktısını kontrol edin.' }
    $yeniPostgres = $true
}

if (-not (PostgresHizmeti)) {
    # Programlar kurulu ama veritabanı hizmeti yok (yarım kalmış kurulum): veritabanını bu betik oluşturur.
    Adim 'PostgreSQL veritabanı oluşturuluyor'
    $bin = Split-Path $psql.FullName
    $veri = Join-Path $Hedef 'pgdata'
    if ((Test-Path $veri) -and (Get-ChildItem $veri -Force | Select-Object -First 1)) {
        throw "$veri klasörü boş değil ama PostgreSQL hizmeti yok. Klasörü yedekleyip silin ve betiği yeniden çalıştırın."
    }
    $ayar.PostgresParolasi = RastgeleParola
    GizliYaz $ayarDosyasi ($ayar | ConvertTo-Json)
    # initdb yönetici yetkilerini bırakarak çalışır; parola dosyası kullanıcının kendi geçici klasöründe olmalı
    # (gizli klasörü yalnızca yöneticiler okuyabilir). Dosya hemen ardından silinir.
    $pwdosya = Join-Path $env:TEMP ("doruk-pg-" + [guid]::NewGuid().ToString('N') + '.txt')
    [IO.File]::WriteAllText($pwdosya, $ayar.PostgresParolasi, (New-Object Text.UTF8Encoding $false))
    $kullanici = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    try {
        foreach ($yerel in 'tr-TR', 'C') {
            if (Test-Path $veri) { Remove-Item $veri -Recurse -Force }
            New-Item -ItemType Directory -Path $veri | Out-Null
            # Hizmet NETWORK SERVICE hesabıyla çalışır; veri klasöründe tam yetki gerekir.
            & icacls $veri /grant '*S-1-5-20:(OI)(CI)F' "*${kullanici}:(OI)(CI)F" | Out-Null
            & (Join-Path $bin 'initdb.exe') -D $veri -U postgres -E UTF8 "--locale=$yerel" --auth=scram-sha-256 "--pwfile=$pwdosya" 2>&1 | Out-Host
            if ($LASTEXITCODE -eq 0) { break }
            if ($yerel -eq 'C') { throw 'PostgreSQL veritabanı oluşturulamadı (initdb). Yukarıdaki çıktıyı kontrol edin.' }
        }
    }
    finally { Remove-Item $pwdosya -Force -ErrorAction SilentlyContinue }
    & (Join-Path $bin 'pg_ctl.exe') register -N 'postgresql-doruk' -D $veri -S auto -U 'NT AUTHORITY\NetworkService' | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL hizmeti kaydedilemedi.' }
    Start-Service 'postgresql-doruk'
    $yeniPostgres = $true
}
elseif (-not $ayar.PostgresParolasi) {
    throw 'Bu bilgisayarda PostgreSQL zaten kurulu. Süper kullanıcı (postgres) parolasını -PostgresParolasi ile verin.'
}
GizliYaz $ayarDosyasi ($ayar | ConvertTo-Json)

function Sql($sorgu, $veritabani = 'postgres') {
    $env:PGPASSWORD = $ayar.PostgresParolasi
    try {
        $sonuc = & $psql.FullName -h localhost -U postgres -d $veritabani -v ON_ERROR_STOP=1 -qAt -c $sorgu 2>&1
        if ($LASTEXITCODE -ne 0) { throw "PostgreSQL komutu başarısız: $sonuc" }
        $sonuc
    }
    finally { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }
}

Adim 'Veritabanı ve roller hazırlanıyor'
for ($i = 0; $i -lt 30; $i++) { try { Sql 'SELECT 1' | Out-Null; break } catch { Start-Sleep 2 } }
if ($yeniPostgres) {
    # Yeni kurulan veritabanı yalnızca bu bilgisayardan erişilebilir olsun.
    Sql "ALTER SYSTEM SET listen_addresses = 'localhost'" | Out-Null
    Get-Service 'postgresql*' | Restart-Service -Force
    for ($i = 0; $i -lt 30; $i++) { try { Sql 'SELECT 1' | Out-Null; break } catch { Start-Sleep 2 } }
}
if ((Sql "SELECT count(*) FROM pg_roles WHERE rolname='doruk'") -eq '0') { Sql "CREATE ROLE doruk LOGIN" | Out-Null }
if ((Sql "SELECT count(*) FROM pg_roles WHERE rolname='doruk_app'") -eq '0') { Sql "CREATE ROLE doruk_app LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE" | Out-Null }
Sql "ALTER ROLE doruk PASSWORD '$($ayar.SahipParolasi)'" | Out-Null
Sql "ALTER ROLE doruk_app PASSWORD '$($ayar.UygulamaParolasi)'" | Out-Null
if ((Sql "SELECT count(*) FROM pg_database WHERE datname='doruk'") -eq '0') { Sql "CREATE DATABASE doruk OWNER doruk" | Out-Null }

# ---- 2. Uygulama dosyaları ----
Adim 'Hizmetler durduruluyor (varsa)'
foreach ($h in 'DorukWorker', 'DorukApi') {
    if (Get-Service $h -ErrorAction SilentlyContinue) { Stop-Service $h -Force; (Get-Service $h).WaitForStatus('Stopped', '00:00:30') }
}

Adim 'Uygulama dosyaları kopyalanıyor'
foreach ($k in 'api', 'worker') {
    & robocopy (Join-Path $paket $k) (Join-Path $Hedef "app\$k") /MIR /NFL /NDL /NJH /NJS /NP /XF appsettings.Production.json | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Dosyalar kopyalanamadı ($k)." }
}

$baglanti = "Host=localhost;Port=5432;Database=doruk;Username=doruk_app;Password=$($ayar.UygulamaParolasi)"
$sahip = "Host=localhost;Port=5432;Database=doruk;Username=doruk;Password=$($ayar.SahipParolasi)"
$loglar = Join-Path $Hedef 'loglar'
$vizite = -not $ViziteKapali

# İlk yönetici, giriş dosyası başarıyla yazılana kadar her çalıştırmada yeniden denenir (önceki denemeler
# yarıda kalmış olabilir). Uygulama zaten bir süper yönetici varsa yenisini oluşturmaz.
$ilkParola = $null
if (-not $ayar.PSObject.Properties['IlkYoneticiTamam'] -or -not $ayar.IlkYoneticiTamam) { $ilkParola = RastgeleParola 16 }

$apiAyar = [ordered]@{
    ConnectionStrings = @{ Doruk = $baglanti; DorukAdmin = $sahip }
    Veritabani        = @{ OtomatikMigration = $true }
    Kasa              = @{ Saglayici = 'Dpapi' }
    Guvenlik          = @{ HttpsYonlendirme = $false }
    Kestrel           = @{ Endpoints = @{ Http = @{ Url = "http://localhost:$Port" } } }
    Loglama           = @{ Klasor = $loglar }
    Sgk               = @{ Vizite = @{ Etkin = $vizite } }
}
if ($ilkParola) { $apiAyar.Kurulum = @{ IlkYonetici = @{ Eposta = $YoneticiEposta; Parola = $ilkParola } } }
$workerAyar = [ordered]@{
    ConnectionStrings = @{ Doruk = $baglanti }
    Kasa              = @{ Saglayici = 'Dpapi' }
    Loglama           = @{ Klasor = $loglar }
    Sgk               = @{ Vizite = @{ Etkin = $vizite } }
}
GizliYaz (Join-Path $Hedef 'app\api\appsettings.Production.json') ($apiAyar | ConvertTo-Json -Depth 6)
GizliYaz (Join-Path $Hedef 'app\worker\appsettings.Production.json') ($workerAyar | ConvertTo-Json -Depth 6)

# ---- 3. Windows hizmetleri ----
Adim 'Windows hizmetleri kuruluyor'
function HizmetKur($ad, $gorunen, $exe, $baslangic) {
    if (-not (Get-Service $ad -ErrorAction SilentlyContinue)) {
        & sc.exe create $ad binPath= "`"$exe`"" start= $baslangic DisplayName= $gorunen | Out-Null
    }
    & sc.exe config $ad start= $baslangic | Out-Null
    & sc.exe failure $ad reset= 86400 actions= restart/10000/restart/30000/restart/60000 | Out-Null
    & sc.exe description $ad "DORUK SGK Teşvik ve Vizite" | Out-Null
}
HizmetKur 'DorukApi' 'Doruk Api' (Join-Path $Hedef 'app\api\Doruk.Api.exe') 'auto'
HizmetKur 'DorukWorker' 'Doruk Worker' (Join-Path $Hedef 'app\worker\Doruk.Worker.exe') 'delayed-auto'
foreach ($ad in 'DorukApi', 'DorukWorker') {
    $anahtar = "HKLM:\SYSTEM\CurrentControlSet\Services\$ad"
    New-ItemProperty -Path $anahtar -Name Environment -PropertyType MultiString -Force `
        -Value @('ASPNETCORE_ENVIRONMENT=Production', 'DOTNET_ENVIRONMENT=Production') | Out-Null
}

Adim 'Program başlatılıyor (ilk açılışta veritabanı tabloları oluşturulur)'
Start-Service DorukApi
$saglik = $null
for ($i = 0; $i -lt 60; $i++) {
    try { $saglik = Invoke-RestMethod "http://localhost:$Port/health" -TimeoutSec 5; if ($saglik.durum -eq 'Healthy') { break } } catch { }
    Start-Sleep 2
}
if ($saglik.durum -ne 'Healthy') { throw "Program açılamadı. Ayrıntı: $loglar klasöründeki doruk.api-*.log" }
Start-Service DorukWorker

# İlk yönetici oluştu; geçici parolayı ayar dosyasından kaldır.
if ($ilkParola) {
    $apiAyar.Remove('Kurulum')
    GizliYaz (Join-Path $Hedef 'app\api\appsettings.Production.json') ($apiAyar | ConvertTo-Json -Depth 6)
    $masaustu = [Environment]::GetFolderPath('Desktop')
    $dosya = Join-Path $masaustu 'DORUK-ilk-giris.txt'
    @"
DORUK SGK - ilk giriş bilgileri
Adres  : http://localhost:$Port
E-posta: $YoneticiEposta
Geçici parola: $ilkParola

İlk girişte parolanızı değiştirip iki aşamalı doğrulamayı (telefon uygulaması) kuracaksınız.
Girişten sonra bu dosyayı silin.
"@ | Set-Content -Path $dosya -Encoding UTF8
    $ayar | Add-Member -NotePropertyName IlkYoneticiTamam -NotePropertyValue $true -Force
    GizliYaz $ayarDosyasi ($ayar | ConvertTo-Json)
}

foreach ($m in 'CommonDesktopDirectory', 'Desktop') {
    $kisayol = Join-Path ([Environment]::GetFolderPath($m)) 'DORUK SGK.url'
    "[InternetShortcut]`r`nURL=http://localhost:$Port/`r`n" | Set-Content -Path $kisayol -Encoding ASCII
}

Adim 'Kurulum tamamlandı'
Write-Host "Program adresi : http://localhost:$Port  (masaüstünde 'DORUK SGK' kısayolu)"
Write-Host "Vizite bağlantısı: $(if ($vizite) { 'AÇIK' } else { 'KAPALI' })"
Write-Host "Loglar         : $loglar"
if ($ilkParola) { Write-Host "İlk giriş bilgileri masaüstündeki DORUK-ilk-giris.txt dosyasında (parola ekrana yazılmadı)." }
