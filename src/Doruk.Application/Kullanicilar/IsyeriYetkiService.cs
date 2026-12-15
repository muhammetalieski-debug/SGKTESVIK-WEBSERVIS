using Doruk.Application.Ortak;
using Doruk.Domain.Kullanicilar;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Kullanicilar;

/// <summary>
/// İşyeri bazlı SORGU / YAZMA / ONAY kontrolü. SGK'ya istek atan her işlem (Faz 2 ve sonrası) önce buradan geçer.
/// </summary>
public sealed class IsyeriYetkiService(IDorukDbContext db, ITenantContext tenant)
{
    public async Task<IsyeriIzni> IzinleriAsync(Guid isyeriId, CancellationToken ct)
    {
        // İşyeri görünmüyorsa (başka kiracı veya yetki yok) hiçbir izin yoktur.
        if (!await db.Workplaces.AnyAsync(w => w.Id == isyeriId, ct).ConfigureAwait(false))
        {
            return IsyeriIzni.Yok;
        }

        if (tenant.TumIsyerleri)
        {
            return IsyeriIzni.Sorgu | IsyeriIzni.Yazma | IsyeriIzni.Onay;
        }

        var kullanici = tenant.KullaniciId;
        var yetki = await db.IsyeriYetkileri
            .Where(y => y.IsyeriId == isyeriId && y.KullaniciId == kullanici)
            .Select(y => new { y.Sorgu, y.Yazma, y.Onay })
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);

        return yetki is null
            ? IsyeriIzni.Yok
            : (yetki.Sorgu ? IsyeriIzni.Sorgu : 0) | (yetki.Yazma ? IsyeriIzni.Yazma : 0) | (yetki.Onay ? IsyeriIzni.Onay : 0);
    }

    /// <summary>İzin yoksa <see cref="ForbiddenException"/> fırlatır.</summary>
    public async Task GerekliAsync(Guid isyeriId, IsyeriIzni izin, CancellationToken ct)
    {
        var izinler = await IzinleriAsync(isyeriId, ct).ConfigureAwait(false);
        if (izinler == IsyeriIzni.Yok)
        {
            throw new NotFoundException("İşyeri bulunamadı.");
        }

        if (!izinler.HasFlag(izin))
        {
            throw new ForbiddenException(izin switch
            {
                IsyeriIzni.Yazma => "Bu işyerinde işlem hazırlama (YAZMA) yetkiniz yok.",
                IsyeriIzni.Onay => "Bu işyerinde SGK'ya gönderim onayı (ONAY) yetkiniz yok.",
                _ => "Bu işyerinde sorgu (SORGU) yetkiniz yok.",
            });
        }
    }
}
