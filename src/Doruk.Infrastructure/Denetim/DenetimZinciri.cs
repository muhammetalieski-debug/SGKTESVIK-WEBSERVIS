using Doruk.Application.Denetim;
using Doruk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Infrastructure.Denetim;

/// <summary>
/// Özet zincirini veritabanındaki <c>audit_log_dogrula()</c> işleviyle doğrular. İşlev çağıranın yetkisiyle
/// (RLS'ye tabi) çalışır: süper yönetici bağlamında tüm zincirler, kiracı bağlamında yalnızca o firmanın zinciri.
/// </summary>
internal sealed class DenetimZinciri(DorukDbContext db) : IDenetimZinciri
{
    public async Task<IReadOnlyList<ZincirDurumu>> DogrulaAsync(CancellationToken ct)
    {
        var sonuc = new List<ZincirDurumu>();
        await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
        try
        {
            var cmd = db.Database.GetDbConnection().CreateCommand();
            await using (cmd.ConfigureAwait(false))
            {
                cmd.CommandText = "SELECT tenant_id, kayit_sayisi, ilk_bozuk_sira, sorun, son_ozet FROM audit_log_dogrula()";
                var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                await using (r.ConfigureAwait(false))
                {
                    while (await r.ReadAsync(ct).ConfigureAwait(false))
                    {
                        sonuc.Add(new ZincirDurumu(
                            r.IsDBNull(0) ? null : r.GetGuid(0),
                            r.GetInt64(1),
                            r.IsDBNull(2) ? null : r.GetInt64(2),
                            r.IsDBNull(3) ? null : r.GetString(3),
                            r.IsDBNull(4) ? null : Convert.ToHexStringLower((byte[])r.GetValue(4))));
                    }
                }
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }

        return sonuc;
    }
}

/// <summary>İstek dışı bağlam (Worker, açılış işleri): IP ve korelasyon kimliği yok.</summary>
internal sealed class BosIstekBaglami : Application.Ortak.IIstekBaglami
{
    public string? IpAdresi => null;

    public string? KorelasyonId => null;
}
