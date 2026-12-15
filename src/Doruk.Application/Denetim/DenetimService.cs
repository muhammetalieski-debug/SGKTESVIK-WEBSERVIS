using System.Text.Json;
using Doruk.Application.Ortak;
using Doruk.Domain.Denetim;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Denetim;

/// <summary>Denetim kaydı listesi satırı. Ayrıntı yalnızca değersiz bilgi taşır (alan adları, roller, sayılar).</summary>
public sealed record DenetimKaydiDto(
    Guid Id,
    long Sira,
    Guid? KiraciId,
    Guid? KullaniciId,
    Guid? IsyeriId,
    string Islem,
    string HedefTur,
    string? HedefId,
    DenetimSonucu Sonuc,
    JsonElement? Ayrinti,
    string? IpAdresi,
    string? KorelasyonId,
    DateTimeOffset Zaman);

/// <summary>Denetim kaydı süzgeci. Tüm alanlar isteğe bağlıdır; <see cref="KiraciId"/> yalnızca süper yöneticide geçerlidir.</summary>
public sealed record DenetimSorgusu(
    DateTimeOffset? Baslangic = null,
    DateTimeOffset? Bitis = null,
    Guid? KullaniciId = null,
    Guid? IsyeriId = null,
    string? Islem = null,
    DenetimSonucu? Sonuc = null,
    Guid? KiraciId = null);

/// <summary>Bir denetim zincirinin (firma veya sistem) doğrulama sonucu.</summary>
/// <param name="KiraciId">Zincirin firması; boşsa sistem zinciri.</param>
/// <param name="KayitSayisi">Zincirdeki kayıt sayısı.</param>
/// <param name="IlkBozukSira">Bozulmanın görüldüğü ilk sıra; zincir sağlamsa boş.</param>
/// <param name="Sorun">Bozulmanın türü (ozet_uyusmuyor, onceki_ozet_uyusmuyor, sira_atlamasi, son_kayit_eksik).</param>
/// <param name="SonOzet">Zincirin son kaydının özeti (onaltılık). Dış ortama yazılarak sonradan karşılaştırılabilir.</param>
public sealed record ZincirDurumu(Guid? KiraciId, long KayitSayisi, long? IlkBozukSira, string? Sorun, string? SonOzet)
{
    public bool Saglam => IlkBozukSira is null;
}

/// <summary>Özet zincirini veritabanında yeniden hesaplayarak doğrular.</summary>
public interface IDenetimZinciri
{
    Task<IReadOnlyList<ZincirDurumu>> DogrulaAsync(CancellationToken ct);
}

/// <summary>Zincir doğrulamasının özeti.</summary>
public sealed record ZincirDogrulamaSonucu(bool Saglam, IReadOnlyList<ZincirDurumu> Zincirler);

/// <summary>
/// Denetim kayıtlarının sorgulanması. Kiracı yöneticisi yalnızca kendi firmasının kayıtlarını görür (uygulama
/// filtresi + RLS); süper yönetici tüm firmaları ve sistem kayıtlarını görür.
/// </summary>
public sealed class DenetimService(IDorukDbContext db, ITenantContext tenant, IDenetimZinciri zincir, DenetimKaydedici denetim)
{
    public async Task<Sayfa<DenetimKaydiDto>> ListeleAsync(DenetimSorgusu s, SayfaIstegi istek, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(istek);
        var q = db.DenetimKayitlari.AsNoTracking();
        if (!tenant.SuperYonetici)
        {
            var t = tenant.GerekliTenantId;
            q = q.Where(x => x.TenantId == t);
        }
        else if (s.KiraciId is { } k)
        {
            q = q.Where(x => x.TenantId == k);
        }

        if (s.Baslangic is { } b)
        {
            q = q.Where(x => x.Zaman >= b);
        }

        if (s.Bitis is { } e)
        {
            q = q.Where(x => x.Zaman < e);
        }

        if (s.KullaniciId is { } u)
        {
            q = q.Where(x => x.KullaniciId == u);
        }

        if (s.IsyeriId is { } w)
        {
            q = q.Where(x => x.IsyeriId == w);
        }

        if (!string.IsNullOrWhiteSpace(s.Islem))
        {
            // "kullanici." gibi bir önek verilirse o gruptaki tüm işlemler döner.
            var islem = s.Islem.Trim();
            q = islem.EndsWith('.') ? q.Where(x => x.Islem.StartsWith(islem)) : q.Where(x => x.Islem == islem);
        }

        if (s.Sonuc is { } r)
        {
            q = q.Where(x => x.Sonuc == r);
        }

        var toplam = await q.CountAsync(ct).ConfigureAwait(false);
        var kayitlar = await q.OrderByDescending(x => x.Zaman).ThenByDescending(x => x.Id)
            .Skip(istek.Atla).Take(istek.GecerliBoyut)
            .ToListAsync(ct).ConfigureAwait(false);
        return new Sayfa<DenetimKaydiDto>([.. kayitlar.Select(Dto)], toplam, istek.GecerliSayfa, istek.GecerliBoyut);
    }

    /// <summary>Tüm zincirleri doğrular (yalnızca süper yönetici) ve doğrulamanın kendisini de denetim kaydına yazar.</summary>
    public async Task<ZincirDogrulamaSonucu> DogrulaAsync(CancellationToken ct)
    {
        if (!tenant.SuperYonetici)
        {
            throw new ForbiddenException("Denetim zinciri doğrulaması yalnızca süper yönetici tarafından yapılabilir.");
        }

        var zincirler = await zincir.DogrulaAsync(ct).ConfigureAwait(false);
        var bozuk = zincirler.Count(z => !z.Saglam);
        await denetim.KaydetAsync(
            new DenetimOlayi("denetim.zincir_dogrula", "sistem")
            {
                Sonuc = bozuk == 0 ? DenetimSonucu.Basarili : DenetimSonucu.Basarisiz,
                Ayrinti = new { zincir = zincirler.Count, bozuk },
            },
            ct).ConfigureAwait(false);
        return new ZincirDogrulamaSonucu(bozuk == 0, zincirler);
    }

    private static DenetimKaydiDto Dto(DenetimKaydi x)
    {
        JsonElement? ayrinti = null;
        if (x.AyrintiJson is { } j)
        {
            using var doc = JsonDocument.Parse(j);
            ayrinti = doc.RootElement.Clone();
        }

        return new DenetimKaydiDto(x.Id, x.Sira, x.TenantId, x.KullaniciId, x.IsyeriId, x.Islem, x.HedefTur, x.HedefId, x.Sonuc, ayrinti, x.IpAdresi, x.KorelasyonId, x.Zaman);
    }
}
