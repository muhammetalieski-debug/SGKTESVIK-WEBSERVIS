<#
.SYNOPSIS
    WS_VİZİTE wsLogin denemesi (yalnızca giriş; SGK'ya veri gönderilmez).

.DESCRIPTION
    DORUK'un P6b Vizite istemcisinin gönderdiği SOAP zarfının aynısını kendi bilgisayarınızdan gönderir ve yalnızca
    sonucu yazar: HTTP durumu, SGK sonuç kodu, açıklama ve belirteç dönüp dönmediği. Bilgiler ekrandan sorulur;
    şifre gizli girilir. Hiçbir bilgi dosyaya, loga veya ekrana yazılmaz; dönen belirteç gösterilmez.

    Eşleme (2026-12-15 kullanıcı kararı): kullaniciAdi = kullanıcı kodu, isyeriKodu = ek kod, isyeriSifresi = işyeri
    şifresi. Kılavuza göre hatalı denemeler hesabı kilitleyebilir: arka arkaya ikiden fazla denemeyin.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\vizite-giris-denemesi.ps1
#>
param(
    [string]$Adres = 'https://uyg.sgk.gov.tr/Ws_Vizite/services/ViziteGonder'
)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$kullanici = Read-Host 'Kullanıcı kodu'
$ekKod = Read-Host 'Ek kod (işyeri kodu)'
$gizli = Read-Host 'İşyeri şifresi' -AsSecureString
$ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($gizli)
try {
    $sifre = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
    $e = { param($s) [Security.SecurityElement]::Escape($s) }
    $zarf = '<soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/" xmlns:ser="http://service.com">' +
        '<soapenv:Body><ser:wsLogin>' +
        "<kullaniciAdi>$(& $e $kullanici.Trim())</kullaniciAdi>" +
        "<isyeriKodu>$(& $e $ekKod.Trim())</isyeriKodu>" +
        "<isyeriSifresi>$(& $e $sifre)</isyeriSifresi>" +
        '</ser:wsLogin></soapenv:Body></soapenv:Envelope>'
    $govde = [Text.Encoding]::UTF8.GetBytes($zarf)
    $zarf = $null
    $sifre = $null

    $istek = [Net.HttpWebRequest]::Create($Adres)
    $istek.Method = 'POST'
    $istek.ContentType = 'text/xml; charset=utf-8'
    $istek.Headers.Add('SOAPAction', '"wsLogin"')
    $istek.Timeout = 30000
    $akis = $istek.GetRequestStream()
    $akis.Write($govde, 0, $govde.Length)
    $akis.Close()

    try { $yanit = $istek.GetResponse() } catch [Net.WebException] { $yanit = $_.Exception.Response; if (-not $yanit) { throw } }
    $okuyucu = New-Object IO.StreamReader($yanit.GetResponseStream(), [Text.Encoding]::UTF8)
    $metin = $okuyucu.ReadToEnd()
    $okuyucu.Close()

    Write-Host "HTTP durumu : $([int]$yanit.StatusCode)"
    try {
        [xml]$x = $metin
        $kod = ($x.SelectNodes('//*[local-name()="sonucKod"]') | Select-Object -First 1).InnerText
        $aciklama = ($x.SelectNodes('//*[local-name()="sonucAciklama"]') | Select-Object -First 1).InnerText
        $belirtec = ($x.SelectNodes('//*[local-name()="wsToken"]') | Select-Object -First 1).InnerText
        $hata = ($x.SelectNodes('//*[local-name()="faultstring"]') | Select-Object -First 1).InnerText
        Write-Host "Sonuç kodu  : $kod"
        Write-Host "Açıklama    : $aciklama"
        Write-Host "Belirteç    : $(if ([string]::IsNullOrWhiteSpace($belirtec)) { 'dönmedi' } else { 'döndü (gösterilmiyor)' })"
        if ($hata) { Write-Host "SOAP hatası : $hata" }
    } catch {
        Write-Host 'Yanıt XML değil; ilk 200 karakter (belirteç içermez):'
        Write-Host ($metin.Substring(0, [Math]::Min(200, $metin.Length)))
    }
} catch {
    Write-Host "Bağlantı hatası: $($_.Exception.GetType().Name): $($_.Exception.Message)"
} finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)
}
