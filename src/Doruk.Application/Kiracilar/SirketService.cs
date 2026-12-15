using Doruk.Application.Denetim;
using Doruk.Application.Ortak;
using Doruk.Domain.Kiracilar;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Kiracilar;

public sealed record SirketDto(Guid Id, string Unvan, string VergiNo, int IsyeriSayisi, uint Surum);

public sealed record SirketOlustur(string Unvan, string VergiNo);

public sealed record SirketGuncelle(string Unvan, string VergiNo, uint Surum);

/// <summary>Şirket yönetimi; her zaman isteği yapanın kiracısıyla sınırlıdır.</summary>
public sealed class SirketService(IDorukDbContext db, ITenantContext tenant, DenetimKaydedici denetim)
{
    public async Task<Sayfa<SirketDto>> ListeleAsync(SayfaIstegi istek, string? ara, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(istek);
        var sorgu = db.Companies.AsQueryable();
        if (!string.IsNullOrWhiteSpace(ara))
        {
            var temiz = ara.Trim();
            var desen = $"%{temiz}%";
            var onEk = $"{temiz}%";
            sorgu = sorgu.Where(c => EF.Functions.Like(c.Unvan, desen) || EF.Functions.Like(c.VergiNo, onEk));
        }

        var toplam = await sorgu.CountAsync(ct).ConfigureAwait(false);
        var kayitlar = await sorgu.OrderBy(c => c.Unvan).Skip(istek.Atla).Take(istek.GecerliBoyut)
            .Select(c => new SirketDto(c.Id, c.Unvan, c.VergiNo, db.Workplaces.Count(w => w.CompanyId == c.Id), c.Surum))
            .ToListAsync(ct).ConfigureAwait(false);
        return new Sayfa<SirketDto>(kayitlar, toplam, istek.GecerliSayfa, istek.GecerliBoyut);
    }

    public async Task<SirketDto> GetirAsync(Guid id, CancellationToken ct) =>
        await db.Companies.Where(c => c.Id == id)
            .Select(c => new SirketDto(c.Id, c.Unvan, c.VergiNo, db.Workplaces.Count(w => w.CompanyId == c.Id), c.Surum))
            .FirstOrDefaultAsync(ct).ConfigureAwait(false)
        ?? throw new NotFoundException("Şirket bulunamadı.");

    public async Task<SirketDto> OlusturAsync(SirketOlustur komut, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(komut);
        var c = new Company(tenant.GerekliTenantId, komut.Unvan, komut.VergiNo);
        await BenzersizMi(c.VergiNo, null, ct).ConfigureAwait(false);
        db.Companies.Add(c);
        denetim.Ekle(new DenetimOlayi("sirket.olustur", "sirket", c.Id.ToString()));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return new SirketDto(c.Id, c.Unvan, c.VergiNo, 0, c.Surum);
    }

    public async Task<SirketDto> GuncelleAsync(Guid id, SirketGuncelle komut, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(komut);
        var c = await db.Companies.FirstOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false)
            ?? throw new NotFoundException("Şirket bulunamadı.");
        SurumKontrolu.Dogrula(c.Surum, komut.Surum);
        c.Guncelle(komut.Unvan, komut.VergiNo);
        await BenzersizMi(c.VergiNo, c.Id, ct).ConfigureAwait(false);
        denetim.Ekle(new DenetimOlayi("sirket.guncelle", "sirket", c.Id.ToString()));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return await GetirAsync(id, ct).ConfigureAwait(false);
    }

    private async Task BenzersizMi(string vergiNo, Guid? haric, CancellationToken ct)
    {
        if (await db.Companies.AnyAsync(c => c.VergiNo == vergiNo && c.Id != haric, ct).ConfigureAwait(false))
        {
            throw new ConflictException("Bu vergi numarasıyla kayıtlı bir şirket zaten var.");
        }
    }
}
