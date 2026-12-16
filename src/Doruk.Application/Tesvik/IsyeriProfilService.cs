using Doruk.Application.Denetim;
using Doruk.Application.Kullanicilar;
using Doruk.Application.Ortak;
using Doruk.Domain.Kullanicilar;
using Doruk.Domain.Ortak;
using Doruk.Domain.Tesvik;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Tesvik;

public sealed record IsyeriProfilDto(
    Guid IsyeriId,
    bool AltIsveren,
    bool? ImalatSektoru,
    bool? Kamu,
    bool? IhaleIsi,
    string BorcDurumu,
    bool? KayitDisiTespit,
    decimal? KisaVadeOrani,
    DateOnly? IlkTescilTarihi,
    bool? TopluIsSozlesmesi,
    bool? LinyitTaskomuru,
    string? TehlikeSinifi,
    bool? AgirIsKazasiSon3Yil,
    bool? IsgKatipSozlesmesi,
    DateOnly? Ek4Baslangic,
    DateTimeOffset? GuncellemeZamani);

public sealed record IsyeriProfilGuncelle(
    bool? ImalatSektoru,
    bool? Kamu,
    bool? IhaleIsi,
    string? BorcDurumu,
    bool? KayitDisiTespit,
    decimal? KisaVadeOrani,
    DateOnly? IlkTescilTarihi,
    bool? TopluIsSozlesmesi,
    bool? LinyitTaskomuru,
    string? TehlikeSinifi,
    bool? AgirIsKazasiSon3Yil,
    bool? IsgKatipSozlesmesi,
    DateOnly? Ek4Baslangic);

/// <summary>Personelin teşvik bilgileri (TC ve ad soyad dönmez; raporda zaten gösterilir).</summary>
public sealed record PersonelBilgiDto(
    Guid Id,
    Guid IsyeriId,
    string TcSonHaneler,
    DateOnly? DogumTarihi,
    string? Cinsiyet,
    DateOnly? IseGiris,
    DateOnly? IstenCikis,
    bool? Engelli,
    bool? OncekiAltiAyIssiz,
    bool? IskurKayitli,
    string? MeslekiBelge,
    bool? SosyalYardimHanesi,
    bool? Kapsam2828,
    bool? ArgePersoneli);

public sealed record PersonelBilgiGuncelle(
    DateOnly? DogumTarihi,
    string? Cinsiyet,
    DateOnly? IseGiris,
    DateOnly? IstenCikis,
    bool? Engelli,
    bool? OncekiAltiAyIssiz,
    bool? IskurKayitli,
    string? MeslekiBelge,
    bool? SosyalYardimHanesi,
    bool? Kapsam2828,
    bool? ArgePersoneli);

/// <summary>İşyeri teşvik profili ve personel teşvik bilgileri (kullanıcının girdiği şartlar). YAZMA yetkisi ister.</summary>
public sealed class IsyeriProfilService(IDorukDbContext db, ITenantContext tenant, IsyeriYetkiService yetki, DenetimKaydedici denetim, TimeProvider saat)
{
    public async Task<IsyeriProfilDto> GetirAsync(Guid isyeriId, CancellationToken ct)
    {
        await yetki.GerekliAsync(isyeriId, IsyeriIzni.Sorgu, ct).ConfigureAwait(false);
        var w = await db.Workplaces.AsNoTracking().FirstAsync(x => x.Id == isyeriId, ct).ConfigureAwait(false);
        var p = await db.IsyeriTesvikProfilleri.AsNoTracking().FirstOrDefaultAsync(x => x.IsyeriId == isyeriId, ct).ConfigureAwait(false)
            ?? new IsyeriTesvikProfili(w.TenantId, isyeriId);
        return Dto(p, w.AltIsverenMi);
    }

    public async Task<IsyeriProfilDto> GuncelleAsync(Guid isyeriId, IsyeriProfilGuncelle g, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(g);
        await yetki.GerekliAsync(isyeriId, IsyeriIzni.Yazma, ct).ConfigureAwait(false);
        var borc = g.BorcDurumu ?? "Bilinmiyor";
        if (!IsyeriTesvikProfili.BorcDegerleri.Contains(borc))
        {
            throw new DomainException("Borç durumu geçersiz.");
        }

        if (g.TehlikeSinifi is { } t && !IsyeriTesvikProfili.TehlikeDegerleri.Contains(t))
        {
            throw new DomainException("Tehlike sınıfı geçersiz.");
        }

        if (g.KisaVadeOrani is < 0 or > 0.1m)
        {
            throw new DomainException("Kısa vadeli sigorta kolları oranı 0 ile 0,10 arasında olmalıdır (ör. 0,0225).");
        }

        var w = await db.Workplaces.AsNoTracking().FirstAsync(x => x.Id == isyeriId, ct).ConfigureAwait(false);
        var p = await db.IsyeriTesvikProfilleri.FirstOrDefaultAsync(x => x.IsyeriId == isyeriId, ct).ConfigureAwait(false);
        if (p is null)
        {
            p = new IsyeriTesvikProfili(tenant.GerekliTenantId, isyeriId);
            db.IsyeriTesvikProfilleri.Add(p);
        }

        p.ImalatSektoru = g.ImalatSektoru;
        p.Kamu = g.Kamu;
        p.IhaleIsi = g.IhaleIsi;
        p.BorcDurumu = borc;
        p.KayitDisiTespit = g.KayitDisiTespit;
        p.KisaVadeOrani = g.KisaVadeOrani;
        p.IlkTescilTarihi = g.IlkTescilTarihi;
        p.TopluIsSozlesmesi = g.TopluIsSozlesmesi;
        p.LinyitTaskomuru = g.LinyitTaskomuru;
        p.TehlikeSinifi = g.TehlikeSinifi;
        p.AgirIsKazasiSon3Yil = g.AgirIsKazasiSon3Yil;
        p.IsgKatipSozlesmesi = g.IsgKatipSozlesmesi;
        p.Ek4Baslangic = g.Ek4Baslangic;
        p.GuncellemeZamani = saat.GetUtcNow();
        denetim.Ekle(new DenetimOlayi("tesvik.isyeri_profili", "isyeri", isyeriId.ToString()) { IsyeriId = isyeriId, Ayrinti = g });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Dto(p, w.AltIsverenMi);
    }

    public async Task<PersonelBilgiDto> PersonelGetirAsync(Guid personelId, CancellationToken ct)
    {
        var p = await (from x in db.Personeller
                       join w in db.Workplaces on x.IsyeriId equals w.Id
                       where x.Id == personelId
                       select x).AsNoTracking().FirstOrDefaultAsync(ct).ConfigureAwait(false) ?? throw new NotFoundException("Personel bulunamadı.");
        await yetki.GerekliAsync(p.IsyeriId, IsyeriIzni.Sorgu, ct).ConfigureAwait(false);
        return new PersonelBilgiDto(p.Id, p.IsyeriId, p.TcSonHaneler, p.DogumTarihi, p.Cinsiyet, p.IseGiris, p.IstenCikis, p.Engelli,
            p.OncekiAltiAyIssiz, p.IskurKayitli, p.MeslekiBelge, p.SosyalYardimHanesi, p.Kapsam2828, p.ArgePersoneli);
    }

    public async Task PersonelGuncelleAsync(Guid personelId, PersonelBilgiGuncelle g, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(g);
        var p = await (from x in db.Personeller
                       join w in db.Workplaces on x.IsyeriId equals w.Id
                       where x.Id == personelId
                       select x).FirstOrDefaultAsync(ct).ConfigureAwait(false) ?? throw new NotFoundException("Personel bulunamadı.");
        await yetki.GerekliAsync(p.IsyeriId, IsyeriIzni.Yazma, ct).ConfigureAwait(false);
        if (!Personel.CinsiyetGecerli(g.Cinsiyet) || !Personel.BelgeGecerli(g.MeslekiBelge))
        {
            throw new DomainException("Cinsiyet K/E, mesleki belge Yok/Myb/MeslekiEgitim olmalıdır.");
        }

        p.DogumTarihi = g.DogumTarihi;
        p.Cinsiyet = g.Cinsiyet;
        p.IseGiris = g.IseGiris;
        p.IstenCikis = g.IstenCikis;
        p.Engelli = g.Engelli;
        p.OncekiAltiAyIssiz = g.OncekiAltiAyIssiz;
        p.IskurKayitli = g.IskurKayitli;
        p.MeslekiBelge = g.MeslekiBelge;
        p.SosyalYardimHanesi = g.SosyalYardimHanesi;
        p.Kapsam2828 = g.Kapsam2828;
        p.ArgePersoneli = g.ArgePersoneli;
        p.Guncellendi(saat.GetUtcNow());
        // Ayrıntıya kişisel veri yazılmaz; yalnızca hangi alanların dolu olduğu.
        denetim.Ekle(new DenetimOlayi("tesvik.personel_bilgisi", "personel", personelId.ToString()) { IsyeriId = p.IsyeriId });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    private static IsyeriProfilDto Dto(IsyeriTesvikProfili p, bool altIsveren) => new(p.IsyeriId, altIsveren, p.ImalatSektoru, p.Kamu, p.IhaleIsi, p.BorcDurumu,
        p.KayitDisiTespit, p.KisaVadeOrani, p.IlkTescilTarihi, p.TopluIsSozlesmesi, p.LinyitTaskomuru, p.TehlikeSinifi, p.AgirIsKazasiSon3Yil,
        p.IsgKatipSozlesmesi, p.Ek4Baslangic, p.GuncellemeZamani);
}
