using Doruk.Application.Denetim;
using Doruk.Application.Kasa;
using Doruk.Application.Kullanicilar;
using Doruk.Application.Ortak;
using Doruk.Domain.Kullanicilar;
using Doruk.Domain.Ortak;
using Doruk.Domain.Tesvik;
using Doruk.RuleEngine.Tesvik;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Tesvik;

public sealed record IsKazasiDto(
    Guid Id,
    Guid IsyeriId,
    string IsyeriUnvan,
    string SicilNo,
    Guid? PersonelId,
    string? PersonelAdi,
    string? TcSonHaneler,
    DateTimeOffset KazaZamani,
    string Sonuc,
    bool Agir,
    DateOnly SonBildirimGunu,
    DateOnly? BildirimTarihi,
    string? BildirimNo,
    string Durum,
    int? KalanIsGunu,
    string? Aciklama);

public sealed record IsKazasiKaydet(Guid IsyeriId, Guid? PersonelId, DateTimeOffset KazaZamani, string Sonuc, DateOnly? BildirimTarihi, string? BildirimNo, string? Aciklama);

/// <summary>Personel seçimi için kısa liste (TC'nin yalnız son iki hanesi).</summary>
public sealed record PersonelSecimi(Guid Id, string? AdSoyad, string TcSonHaneler);

/// <summary>
/// İş kazası kayıtları ve SGK'ya bildirim süresi takibi. Süre: 5510 s.K. m.13, kazadan sonraki 3 iş günü (parametre
/// tablosundan). İş günü hesabında cumartesi ve pazar sayılmaz; resmî tatiller DÜŞÜLMEZ (son gün olduğundan erken
/// görünebilir, bu güvenli taraftır). DORUK bildirim göndermez; bildirim SGK e-Bildirim'den yapılır ve tarihi buraya girilir.
/// </summary>
public sealed class IsKazasiService(
    IDorukDbContext db,
    ITenantContext tenant,
    IsyeriYetkiService yetki,
    IGizliVeriKoruyucu koruyucu,
    MevzuatService mevzuat,
    DenetimKaydedici denetim,
    TimeProvider saat)
{
    public const string Bildirildi = "Bildirildi";
    public const string GecBildirildi = "GecBildirildi";
    public const string Bekliyor = "Bekliyor";
    public const string SuresiGecti = "SuresiGecti";

    private static readonly TimeZoneInfo Turkiye = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    /// <summary>Kaza gününden sonraki <paramref name="isGunu"/>'ncü iş günü (cumartesi/pazar atlanır).</summary>
    public static DateOnly SonBildirimGunu(DateOnly kaza, int isGunu)
    {
        var gun = kaza;
        for (var sayac = 0; sayac < isGunu;)
        {
            gun = gun.AddDays(1);
            if (gun.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                sayac++;
            }
        }

        return gun;
    }

    /// <summary>İki tarih arasındaki iş günü sayısı (başlangıç hariç, bitiş dahil).</summary>
    public static int IsGunuFarki(DateOnly bas, DateOnly bit)
    {
        var n = 0;
        for (var g = bas.AddDays(1); g <= bit; g = g.AddDays(1))
        {
            if (g.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                n++;
            }
        }

        return n;
    }

    public async Task<IReadOnlyList<IsKazasiDto>> ListeleAsync(Guid? isyeriId, bool sadeceBekleyen, CancellationToken ct)
    {
        var sure = await BildirimSuresiAsync(ct).ConfigureAwait(false);
        var kayitlar = await (from k in db.IsKazalari.AsNoTracking()
                              join w in db.Workplaces.AsNoTracking() on k.IsyeriId equals w.Id
                              join p in db.Personeller.AsNoTracking() on k.PersonelId equals p.Id into pj
                              from p in pj.DefaultIfEmpty()
                              where isyeriId == null || k.IsyeriId == isyeriId
                              orderby k.KazaZamani descending
                              select new { k, w.Unvan, w.SicilNo, p })
            .Take(1000).ToListAsync(ct).ConfigureAwait(false);
        var bugun = Bugun();
        var sonuc = new List<IsKazasiDto>(kayitlar.Count);
        foreach (var x in kayitlar)
        {
            var dto = Dto(x.k, x.Unvan, x.SicilNo, x.p is null ? null : await AdAsync(x.p, ct).ConfigureAwait(false), x.p?.TcSonHaneler, sure, bugun);
            if (!sadeceBekleyen || dto.Durum is Bekliyor or SuresiGecti)
            {
                sonuc.Add(dto);
            }
        }

        return sonuc;
    }

    public async Task<IReadOnlyList<PersonelSecimi>> PersonellerAsync(Guid isyeriId, CancellationToken ct)
    {
        await yetki.GerekliAsync(isyeriId, IsyeriIzni.Sorgu, ct).ConfigureAwait(false);
        var liste = await db.Personeller.AsNoTracking().Where(p => p.IsyeriId == isyeriId).Take(5000).ToListAsync(ct).ConfigureAwait(false);
        var sonuc = new List<PersonelSecimi>(liste.Count);
        foreach (var p in liste)
        {
            sonuc.Add(new PersonelSecimi(p.Id, await AdAsync(p, ct).ConfigureAwait(false), p.TcSonHaneler));
        }

        return [.. sonuc.OrderBy(p => p.AdSoyad, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), true))];
    }

    public async Task<IsKazasiDto> EkleAsync(IsKazasiKaydet k, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(k);
        var tenantId = tenant.GerekliTenantId;
        await yetki.GerekliAsync(k.IsyeriId, IsyeriIzni.Yazma, ct).ConfigureAwait(false);
        await PersonelDenetleAsync(k, ct).ConfigureAwait(false);
        var simdi = saat.GetUtcNow();
        var kaza = new IsKazasi(tenantId, k.IsyeriId, k.PersonelId, k.KazaZamani, k.Sonuc, tenant.KullaniciId, simdi);
        kaza.Guncelle(k.PersonelId, k.KazaZamani, k.Sonuc, k.BildirimTarihi, k.BildirimNo, k.Aciklama, simdi);
        db.IsKazalari.Add(kaza);
        denetim.Ekle(new DenetimOlayi("tesvik.is_kazasi_ekle", "is_kazasi", kaza.Id.ToString()) { IsyeriId = k.IsyeriId, Ayrinti = new { k.Sonuc } });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return await GetirAsync(kaza.Id, ct).ConfigureAwait(false);
    }

    public async Task<IsKazasiDto> GuncelleAsync(Guid id, IsKazasiKaydet k, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(k);
        var kaza = await BulAsync(id, ct).ConfigureAwait(false);
        if (k.IsyeriId != kaza.IsyeriId)
        {
            throw new DomainException("Kazanın işyeri değiştirilemez; kaydı silip doğru işyerine yeniden girin.");
        }

        await PersonelDenetleAsync(k, ct).ConfigureAwait(false);
        kaza.Guncelle(k.PersonelId, k.KazaZamani, k.Sonuc, k.BildirimTarihi, k.BildirimNo, k.Aciklama, saat.GetUtcNow());
        denetim.Ekle(new DenetimOlayi("tesvik.is_kazasi_guncelle", "is_kazasi", id.ToString())
        {
            IsyeriId = kaza.IsyeriId,
            Ayrinti = new { k.Sonuc, Bildirildi = k.BildirimTarihi is not null },
        });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return await GetirAsync(id, ct).ConfigureAwait(false);
    }

    public async Task SilAsync(Guid id, CancellationToken ct)
    {
        var kaza = await BulAsync(id, ct).ConfigureAwait(false);
        db.IsKazalari.Remove(kaza);
        denetim.Ekle(new DenetimOlayi("tesvik.is_kazasi_sil", "is_kazasi", id.ToString()) { IsyeriId = kaza.IsyeriId });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Panel için: bildirim süresi geçmiş ve süresi içinde bekleyen kaza sayısı.</summary>
    public async Task<(int Geciken, int Bekleyen)> BekleyenSayisiAsync(CancellationToken ct)
    {
        var liste = await ListeleAsync(null, sadeceBekleyen: true, ct).ConfigureAwait(false);
        return (liste.Count(k => k.Durum == SuresiGecti), liste.Count(k => k.Durum == Bekliyor));
    }

    private async Task<IsKazasiDto> GetirAsync(Guid id, CancellationToken ct)
    {
        var sure = await BildirimSuresiAsync(ct).ConfigureAwait(false);
        var x = await (from k in db.IsKazalari.AsNoTracking()
                       join w in db.Workplaces.AsNoTracking() on k.IsyeriId equals w.Id
                       join p in db.Personeller.AsNoTracking() on k.PersonelId equals p.Id into pj
                       from p in pj.DefaultIfEmpty()
                       where k.Id == id
                       select new { k, w.Unvan, w.SicilNo, p }).FirstAsync(ct).ConfigureAwait(false);
        return Dto(x.k, x.Unvan, x.SicilNo, x.p is null ? null : await AdAsync(x.p, ct).ConfigureAwait(false), x.p?.TcSonHaneler, sure, Bugun());
    }

    private async Task<IsKazasi> BulAsync(Guid id, CancellationToken ct)
    {
        var kaza = await (from k in db.IsKazalari
                          join w in db.Workplaces on k.IsyeriId equals w.Id
                          where k.Id == id
                          select k).FirstOrDefaultAsync(ct).ConfigureAwait(false) ?? throw new NotFoundException("İş kazası kaydı bulunamadı.");
        await yetki.GerekliAsync(kaza.IsyeriId, IsyeriIzni.Yazma, ct).ConfigureAwait(false);
        return kaza;
    }

    private async Task PersonelDenetleAsync(IsKazasiKaydet k, CancellationToken ct)
    {
        if (k.PersonelId is { } pid && !await db.Personeller.AnyAsync(p => p.Id == pid && p.IsyeriId == k.IsyeriId, ct).ConfigureAwait(false))
        {
            throw new DomainException("Seçilen personel bu işyerine ait değil.");
        }
    }

    private async Task<int> BildirimSuresiAsync(CancellationToken ct)
    {
        var paket = await mevzuat.PaketAsync(ct).ConfigureAwait(false);
        return (int)paket.Parametreler.Gerekli(ParametreAnahtari.IsKazasiBildirimIsGunu, DateOnly.FromDateTime(saat.GetUtcNow().UtcDateTime)).Deger;
    }

    private DateOnly Bugun() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(saat.GetUtcNow(), Turkiye).DateTime);

    private static IsKazasiDto Dto(IsKazasi k, string unvan, string sicil, string? ad, string? sonHaneler, int sure, DateOnly bugun)
    {
        var kazaGunu = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(k.KazaZamani, Turkiye).DateTime);
        var son = SonBildirimGunu(kazaGunu, sure);
        string durum;
        int? kalan = null;
        if (k.BildirimTarihi is { } b)
        {
            durum = b <= son ? Bildirildi : GecBildirildi;
        }
        else if (bugun <= son)
        {
            durum = Bekliyor;
            kalan = IsGunuFarki(bugun, son);
        }
        else
        {
            durum = SuresiGecti;
        }

        return new IsKazasiDto(k.Id, k.IsyeriId, unvan, sicil, k.PersonelId, ad, sonHaneler, k.KazaZamani, k.Sonuc, k.Agir, son, k.BildirimTarihi,
            k.BildirimNo, durum, kalan, k.Aciklama);
    }

    private async Task<string?> AdAsync(Personel p, CancellationToken ct)
    {
        if (p.AdSoyad is not { } a)
        {
            return null;
        }

        try
        {
            return await koruyucu.CozAsync(p.TenantId, $"{AphbIceAktarmaService.AdBaglami}:{p.IsyeriId:N}", a, ct).ConfigureAwait(false);
        }
        catch (GizliVeriException)
        {
            return null;
        }
    }
}
