using Doruk.Application.Denetim;
using Doruk.Application.Ortak;
using Doruk.Domain.Isyerleri;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Isyerleri;

public sealed record SicilBilesenleri(
    string SicilNo,
    string Bicimli,
    string Mahiyet,
    string IsKolu,
    string YeniUnite,
    string EskiUnite,
    string SiraNo,
    string IlKodu,
    string IlceKodu,
    string KontrolNo,
    string AltIsverenNo,
    bool AltIsverenMi,
    string MuhtasarAnahtari)
{
    public static SicilBilesenleri From(SicilNo s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return new(s.Deger, s.Bicimli, s.Mahiyet, s.IsKolu, s.YeniUnite, s.EskiUnite, s.SiraNo, s.IlKodu,
            s.IlceKodu, s.KontrolNo, s.AltIsverenNo, s.AltIsverenMi, s.MuhtasarAnahtari);
    }
}

public sealed record IsyeriDto(
    Guid Id,
    Guid SirketId,
    string SirketUnvan,
    string Unvan,
    SicilBilesenleri Sicil,
    bool AltIsverenMi,
    bool Aktif,
    uint Surum);

public sealed record IsyeriOlustur(Guid SirketId, string SicilNo, string Unvan);

public sealed record IsyeriGuncelle(string SicilNo, string Unvan, bool Aktif, uint Surum);

/// <summary>İşyeri yönetimi; her zaman isteği yapanın kiracısıyla sınırlıdır.</summary>
public sealed class IsyeriService(IDorukDbContext db, ITenantContext tenant, DenetimKaydedici denetim)
{
    public async Task<Sayfa<IsyeriDto>> ListeleAsync(SayfaIstegi istek, Guid? sirketId, string? ara, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(istek);
        var sorgu = db.Workplaces.AsQueryable();
        if (sirketId is { } sid)
        {
            sorgu = sorgu.Where(w => w.CompanyId == sid);
        }

        if (!string.IsNullOrWhiteSpace(ara))
        {
            var temiz = ara.Trim();
            var desen = $"%{temiz}%";
            sorgu = sorgu.Where(w => EF.Functions.Like(w.Unvan, desen) || EF.Functions.Like(w.SicilNo, desen));
        }

        var toplam = await sorgu.CountAsync(ct).ConfigureAwait(false);
        var satirlar = await Projeksiyon(sorgu.OrderBy(w => w.Unvan).Skip(istek.Atla).Take(istek.GecerliBoyut))
            .ToListAsync(ct).ConfigureAwait(false);
        return new Sayfa<IsyeriDto>(satirlar.Select(Dto).ToList(), toplam, istek.GecerliSayfa, istek.GecerliBoyut);
    }

    public async Task<IsyeriDto> GetirAsync(Guid id, CancellationToken ct)
    {
        var satir = await Projeksiyon(db.Workplaces.Where(w => w.Id == id)).FirstOrDefaultAsync(ct).ConfigureAwait(false)
            ?? throw new NotFoundException("İşyeri bulunamadı.");
        return Dto(satir);
    }

    public async Task<IsyeriDto> OlusturAsync(IsyeriOlustur komut, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(komut);
        var tenantId = tenant.GerekliTenantId;
        // Şirket kiracı filtresinden geçer: başka kiracının şirketine işyeri eklenemez.
        if (!await db.Companies.AnyAsync(c => c.Id == komut.SirketId, ct).ConfigureAwait(false))
        {
            throw new NotFoundException("Şirket bulunamadı.");
        }

        var sicil = SicilNo.Parse(komut.SicilNo);
        await BenzersizMi(sicil.Deger, null, ct).ConfigureAwait(false);
        var w = new Workplace(tenantId, komut.SirketId, sicil, komut.Unvan);
        db.Workplaces.Add(w);
        denetim.Ekle(new DenetimOlayi("isyeri.olustur", "isyeri", w.Id.ToString()) { IsyeriId = w.Id, Ayrinti = new { sirketId = w.CompanyId } });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return await GetirAsync(w.Id, ct).ConfigureAwait(false);
    }

    public async Task<IsyeriDto> GuncelleAsync(Guid id, IsyeriGuncelle komut, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(komut);
        var w = await db.Workplaces.FirstOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false)
            ?? throw new NotFoundException("İşyeri bulunamadı.");
        SurumKontrolu.Dogrula(w.Surum, komut.Surum);
        var sicil = SicilNo.Parse(komut.SicilNo);
        await BenzersizMi(sicil.Deger, w.Id, ct).ConfigureAwait(false);
        w.Guncelle(sicil, komut.Unvan, komut.Aktif);
        denetim.Ekle(new DenetimOlayi("isyeri.guncelle", "isyeri", w.Id.ToString()) { IsyeriId = w.Id, Ayrinti = new { aktif = komut.Aktif } });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return await GetirAsync(id, ct).ConfigureAwait(false);
    }

    /// <summary>Kaydetmeden sicil numarasını ayrıştırır (arayüzde anlık doğrulama için).</summary>
    public static SicilBilesenleri Cozumle(string sicilNo) => SicilBilesenleri.From(SicilNo.Parse(sicilNo));

    private async Task BenzersizMi(string sicilNo, Guid? haric, CancellationToken ct)
    {
        if (await db.Workplaces.AnyAsync(w => w.SicilNo == sicilNo && w.Id != haric, ct).ConfigureAwait(false))
        {
            throw new ConflictException("Bu sicil numarasıyla kayıtlı bir işyeri zaten var.");
        }
    }

    private IQueryable<Satir> Projeksiyon(IQueryable<Workplace> sorgu) =>
        from w in sorgu
        join c in db.Companies on w.CompanyId equals c.Id
        select new Satir(w.Id, w.CompanyId, c.Unvan, w.Unvan, w.SicilNo, w.AltIsverenMi, w.Aktif, w.Surum);

    private static IsyeriDto Dto(Satir s) =>
        new(s.Id, s.SirketId, s.SirketUnvan, s.Unvan, SicilBilesenleri.From(SicilNo.Parse(s.SicilNo)), s.AltIsverenMi, s.Aktif, s.Surum);

    private sealed record Satir(Guid Id, Guid SirketId, string SirketUnvan, string Unvan, string SicilNo, bool AltIsverenMi, bool Aktif, uint Surum);
}
