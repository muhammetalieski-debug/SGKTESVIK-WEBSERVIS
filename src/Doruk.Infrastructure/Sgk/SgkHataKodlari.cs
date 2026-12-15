using Doruk.Application.Sgk;
using Doruk.Domain.Sgk;
using Doruk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Infrastructure.Sgk;

/// <summary>Hata kodu sözlüğü; bilinmeyen kod açıklamasız eklenir (eşzamanlı eklemede ikinci ekleme yok sayılır).</summary>
internal sealed class SgkHataKodlari(DorukDbContext db, TimeProvider saat) : ISgkHataKodlari
{
    public async Task<SgkHataKodu> BulVeyaEkleAsync(SgkServisi servis, string kod, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(kod);
        var k = kod.Length <= SgkHataKodu.KodMaxLength ? kod : kod[..SgkHataKodu.KodMaxLength];
        var mevcut = await db.SgkHataKodlari.AsNoTracking().FirstOrDefaultAsync(x => x.Servis == servis && x.Kod == k, ct).ConfigureAwait(false);
        if (mevcut is not null)
        {
            return mevcut;
        }

        var s = servis.ToString();
        var zaman = saat.GetUtcNow();
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO sgk_error_codes (service, code, first_seen_at) VALUES ({s}, {k}, {zaman}) ON CONFLICT DO NOTHING", ct).ConfigureAwait(false);
        return await db.SgkHataKodlari.AsNoTracking().FirstAsync(x => x.Servis == servis && x.Kod == k, ct).ConfigureAwait(false);
    }
}
