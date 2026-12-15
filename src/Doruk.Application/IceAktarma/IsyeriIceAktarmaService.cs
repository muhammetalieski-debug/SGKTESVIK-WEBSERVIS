using System.Globalization;
using System.Text;
using Doruk.Application.Denetim;
using Doruk.Application.Isyerleri;
using Doruk.Application.Kasa;
using Doruk.Application.Ortak;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Kiracilar;
using Doruk.Domain.Ortak;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.IceAktarma;

/// <summary>İçe aktarma satırının sonucu. Şifre ve kullanıcı kodu değerleri hiçbir zaman dönmez.</summary>
public sealed record IceAktarmaSatiri(
    int SatirNo,
    string? SirketUnvan,
    string? VergiNo,
    string? SicilNo,
    string? IsyeriUnvan,
    string Islem,
    IReadOnlyList<string> GirilenAlanlar,
    IReadOnlyList<string> Hatalar);

public sealed record IceAktarmaSonucu(
    bool Kaydedildi,
    int SatirSayisi,
    int HataliSatir,
    int YeniSirket,
    int YeniIsyeri,
    int GuncellenenIsyeri,
    int KimlikYazilanIsyeri,
    IReadOnlyList<IceAktarmaSatiri> Satirlar);

/// <summary>
/// İşyerlerini ve SGK giriş bilgilerini Excel/CSV dosyasından toplu alır. Önce önizleme yapılır; kayıt yalnızca
/// hiçbir satırda hata yoksa ve tek işlemde yapılır. Dosya saklanmaz; şifreler okunur okunmaz kasada şifrelenir.
/// <list type="bullet">
/// <item>Şirket vergi numarasıyla bulunur, yoksa oluşturulur.</item>
/// <item>İşyeri sicil numarasıyla bulunur, yoksa oluşturulur; varsa yalnızca dolu giriş bilgileri güncellenir.</item>
/// </list>
/// Yalnızca kiracı yöneticisi kullanabilir (uç politikası).
/// </summary>
public sealed class IsyeriIceAktarmaService(IDorukDbContext db, ITenantContext tenant, IGizliVeriKoruyucu koruyucu, DenetimKaydedici denetim, TimeProvider saat)
{
    /// <summary>Şablon başlıkları; sütunlar bu adlarla (büyük/küçük harf ve Türkçe karakter duyarsız) eşlenir.</summary>
    public static readonly string[] Basliklar =
        ["Şirket Unvanı", "Vergi No", "İşyeri Sicil No", "İşyeri Unvanı", "Kullanıcı Kodu", "Ek Kod", "İşyeri Şifresi", "Sistem Şifresi"];

    private enum Alan { SirketUnvan, VergiNo, SicilNo, IsyeriUnvan, KullaniciKodu, EkKod, IsyeriSifresi, SistemSifresi }

    /// <summary>Excel'in Türkçe ayarlarıyla doğrudan açılan CSV şablonu (UTF-8 BOM, noktalı virgül).</summary>
    public static byte[] Sablon()
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';', Basliklar));
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    public async Task<IceAktarmaSonucu> IceAktarAsync(Stream dosya, string dosyaAdi, bool kaydet, CancellationToken ct)
    {
        var tenantId = tenant.GerekliTenantId;
        var tablo = TabloOkuyucu.Oku(dosya, dosyaAdi);
        if (tablo.Count < 2)
        {
            throw new DomainException("Dosyada başlık satırından sonra en az bir satır olmalıdır.");
        }

        var sutunlar = SutunlariEsle(tablo[0]);
        var sirketler = await db.Companies.ToDictionaryAsync(c => c.VergiNo, ct).ConfigureAwait(false);
        var isyerleri = await db.Workplaces.ToDictionaryAsync(w => w.SicilNo, ct).ConfigureAwait(false);
        var kimlikler = await db.IsyeriSgkKimlikleri.ToDictionaryAsync(k => k.IsyeriId, ct).ConfigureAwait(false);

        var satirlar = new List<IceAktarmaSatiri>();
        var plan = new List<(string VergiNo, string SirketUnvan, SicilNo Sicil, string IsyeriUnvan, List<(SgkKimlikAlani Alan, string Deger)> Kimlik)>();
        var gorulenSicil = new HashSet<string>();
        for (var i = 1; i < tablo.Count; i++)
        {
            var h = tablo[i];
            string? Al(Alan a) => sutunlar.TryGetValue(a, out var k) && k < h.Length && !string.IsNullOrWhiteSpace(h[k]) ? h[k].Trim() : null;
            var hatalar = new List<string>();

            var sirketUnvan = Al(Alan.SirketUnvan);
            var vergiNo = new string((Al(Alan.VergiNo) ?? string.Empty).Where(ch => !char.IsWhiteSpace(ch) && ch is not '-' and not '.' and not '/').ToArray());
            var sicilMetin = Al(Alan.SicilNo);
            var isyeriUnvan = Al(Alan.IsyeriUnvan);

            if (vergiNo.Length is not (10 or 11) || !vergiNo.All(char.IsAsciiDigit))
            {
                hatalar.Add("Vergi numarası 10 veya 11 haneli olmalıdır.");
            }
            else if (!sirketler.ContainsKey(vergiNo) && string.IsNullOrEmpty(sirketUnvan) && !plan.Any(p => p.VergiNo == vergiNo))
            {
                hatalar.Add("Yeni şirket için şirket unvanı gerekir.");
            }

            SicilNo? sicil = null;
            if (!SicilNo.TryParse(sicilMetin, out sicil, out var sicilHata))
            {
                hatalar.Add(sicilMetin is not null && sicilMetin.Contains('E', StringComparison.OrdinalIgnoreCase)
                    ? "Sicil numarası Excel'de sayıya dönüşmüş. Sütunu 'Metin' biçimine alıp numarayı yeniden girin."
                    : sicilHata);
            }
            else if (!gorulenSicil.Add(sicil.Deger))
            {
                hatalar.Add("Bu sicil numarası dosyada birden fazla kez geçiyor.");
            }

            var mevcut = sicil is not null && isyerleri.TryGetValue(sicil.Deger, out var w) ? w : null;
            if (sicil is not null && mevcut is not null && mevcut.CompanyId != (sirketler.TryGetValue(vergiNo, out var c0) ? c0.Id : Guid.Empty))
            {
                hatalar.Add("İşyeri kayıtlı, ancak başka bir şirkete bağlı.");
            }

            if (mevcut is null && string.IsNullOrEmpty(isyeriUnvan))
            {
                hatalar.Add("Yeni işyeri için işyeri unvanı gerekir.");
            }

            var kimlik = new List<(SgkKimlikAlani, string)>();
            var guncelle = new SgkKimlikGuncelle(Al(Alan.KullaniciKodu), Al(Alan.EkKod), Al(Alan.SistemSifresi), Al(Alan.IsyeriSifresi), null);
            if (guncelle is not { KullaniciAdi: null, EkKullaniciKodu: null, SistemSifresi: null, IsyeriSifresi: null })
            {
                try
                {
                    kimlik = SgkKimlikService.Dogrula(guncelle);
                }
                catch (DomainException e)
                {
                    // Mesaj girilen değeri içermez (SgkKimlikService sözleşmesi).
                    hatalar.Add(e.Message);
                }
            }

            satirlar.Add(new IceAktarmaSatiri(
                i + 1,
                sirketUnvan,
                vergiNo.Length == 0 ? null : vergiNo,
                sicil?.Deger ?? sicilMetin,
                isyeriUnvan ?? mevcut?.Unvan,
                hatalar.Count > 0 ? "Hata" : mevcut is null ? "Yeni işyeri" : "Güncelleme",
                kimlik.Select(k => AlanAdi(k.Item1)).ToList(),
                hatalar));
            if (hatalar.Count == 0)
            {
                plan.Add((vergiNo, sirketUnvan ?? string.Empty, sicil!, isyeriUnvan ?? mevcut!.Unvan, kimlik));
            }
        }

        var hatali = satirlar.Count(s => s.Hatalar.Count > 0);
        var yeniSirket = plan.Select(p => p.VergiNo).Distinct().Count(v => !sirketler.ContainsKey(v));
        var yeniIsyeri = plan.Count(p => !isyerleri.ContainsKey(p.Sicil.Deger));
        var kimlikli = plan.Count(p => p.Kimlik.Count > 0);
        if (!kaydet || hatali > 0)
        {
            return new IceAktarmaSonucu(false, satirlar.Count, hatali, yeniSirket, yeniIsyeri, plan.Count - yeniIsyeri, kimlikli, satirlar);
        }

        var simdi = saat.GetUtcNow();
        foreach (var p in plan)
        {
            if (!sirketler.TryGetValue(p.VergiNo, out var sirket))
            {
                sirket = new Company(tenantId, p.SirketUnvan, p.VergiNo);
                db.Companies.Add(sirket);
                sirketler[p.VergiNo] = sirket;
            }

            if (!isyerleri.TryGetValue(p.Sicil.Deger, out var isyeri))
            {
                isyeri = new Workplace(tenantId, sirket.Id, p.Sicil, p.IsyeriUnvan);
                db.Workplaces.Add(isyeri);
                isyerleri[p.Sicil.Deger] = isyeri;
            }

            if (p.Kimlik.Count == 0)
            {
                continue;
            }

            if (!kimlikler.TryGetValue(isyeri.Id, out var k))
            {
                k = new IsyeriSgkKimligi(tenantId, isyeri.Id);
                db.IsyeriSgkKimlikleri.Add(k);
                kimlikler[isyeri.Id] = k;
            }

            foreach (var (alan, deger) in p.Kimlik)
            {
                var sifreli = await koruyucu.SifreleAsync(tenantId, SgkKimlikService.Baglam(isyeri.Id, alan), deger, ct).ConfigureAwait(false);
                k.Yaz(alan, sifreli, alan == SgkKimlikAlani.KullaniciAdi ? deger[^2..] : null);
            }

            k.Damgala(tenant.KullaniciId, simdi);
        }

        denetim.Ekle(new DenetimOlayi("isyeri.ice_aktar", "kiraci", tenantId.ToString())
        {
            KiraciId = tenantId,
            Ayrinti = new { satir = plan.Count, yeniSirket, yeniIsyeri, guncellenenIsyeri = plan.Count - yeniIsyeri, kimlikYazilanIsyeri = kimlikli },
        });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return new IceAktarmaSonucu(true, satirlar.Count, 0, yeniSirket, yeniIsyeri, plan.Count - yeniIsyeri, kimlikli, satirlar);
    }

    private static Dictionary<Alan, int> SutunlariEsle(string[] baslik)
    {
        var sonuc = new Dictionary<Alan, int>();
        for (var i = 0; i < baslik.Length; i++)
        {
            var n = Normalize(baslik[i]);
            for (var a = 0; a < Basliklar.Length; a++)
            {
                if (n == Normalize(Basliklar[a]))
                {
                    sonuc.TryAdd((Alan)a, i);
                }
            }
        }

        var eksik = new[] { Alan.VergiNo, Alan.SicilNo }.Where(a => !sonuc.ContainsKey(a)).Select(a => Basliklar[(int)a]).ToList();
        if (eksik.Count > 0)
        {
            throw new DomainException($"Başlık satırında zorunlu sütun yok: {string.Join(", ", eksik)}. Şablonu indirip kullanın.");
        }

        return sonuc;
    }

    private static string Normalize(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in s.Trim().ToLower(CultureInfo.GetCultureInfo("tr-TR")))
        {
            var k = ch switch { 'ş' => 's', 'ı' => 'i', 'ğ' => 'g', 'ü' => 'u', 'ö' => 'o', 'ç' => 'c', 'i' => 'i', _ => ch };
            if (char.IsAsciiLetterOrDigit(k))
            {
                sb.Append(k);
            }
        }

        return sb.ToString();
    }

    private static string AlanAdi(SgkKimlikAlani a) => a switch
    {
        SgkKimlikAlani.KullaniciAdi => "Kullanıcı kodu",
        SgkKimlikAlani.EkKullaniciKodu => "Ek kod",
        SgkKimlikAlani.SistemSifresi => "Sistem şifresi",
        SgkKimlikAlani.IsyeriSifresi => "İşyeri şifresi",
        _ => a.ToString(),
    };
}
