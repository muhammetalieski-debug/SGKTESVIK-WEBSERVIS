using System.Collections.Concurrent;
using System.Security.Cryptography;
using Doruk.Application.Kasa;
using Doruk.Application.Ortak;
using Doruk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;

namespace Doruk.Infrastructure.Kasa;

/// <summary>Açılmış firma veri anahtarlarının kısa süreli bellek önbelleği (her istekte kasaya gidilmesin).</summary>
internal sealed class VeriAnahtariOnbellegi(KasaSecenekleri ayar) : IDisposable
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    public TimeSpan Sure => TimeSpan.FromMinutes(Math.Max(1, ayar.OnbellekDakika));

    public bool Al<T>(string anahtar, out T? deger) => _cache.TryGetValue(anahtar, out deger);

    public void Koy<T>(string anahtar, T deger) => _cache.Set(anahtar, deger, Sure);

    public void Unut(string anahtar) => _cache.Remove(anahtar);

    public void Dispose() => _cache.Dispose();
}

/// <summary>
/// Sistem veri anahtarları (kiracısız). Açılışta <see cref="KasaBaslatici"/> tarafından yüklenir; oturum çerezi
/// anahtarlarının şifrelenmesi gibi eşzamanlı (senkron) yollar buradan okur.
/// </summary>
internal sealed class SistemAnahtarHalkasi
{
    private readonly ConcurrentDictionary<int, byte[]> _surumler = new();

    public int AktifSurum { get; private set; }

    public bool Yuklendi => AktifSurum > 0;

    public void Ekle(int surum, byte[] anahtar, bool aktif)
    {
        _surumler[surum] = anahtar;
        if (aktif && surum > AktifSurum)
        {
            AktifSurum = surum;
        }
    }

    public byte[] Al(int surum) => _surumler.TryGetValue(surum, out var a)
        ? a
        : throw new GizliVeriException(Yuklendi ? "Sistem veri anahtarının bu sürümü bulunamadı." : "Sistem veri anahtarları yüklenmedi.");

    public (int Surum, byte[] Anahtar) Aktif() => (AktifSurum, Al(AktifSurum));
}

/// <summary>
/// Firma veri anahtarlarını bulur, gerekirse oluşturur ve kasayla açar. Veritabanına ayrı bir bağlamla erişir;
/// çağıranın bekleyen değişiklikleri kaydedilmez.
/// </summary>
internal sealed class VeriAnahtariDeposu(
    DbContextOptions<DorukDbContext> secenekler,
    ITenantContext tenant,
    IAnahtarKasasi kasa,
    VeriAnahtariOnbellegi onbellek,
    SistemAnahtarHalkasi sistem,
    TimeProvider saat)
{
    public async Task<(int Surum, byte[] Anahtar)> AktifAsync(Guid? tenantId, CancellationToken ct)
    {
        if (tenantId is null)
        {
            return sistem.Aktif();
        }

        var anahtar = $"aktif:{tenantId:N}";
        if (onbellek.Al<(int, byte[])>(anahtar, out var deger))
        {
            return deger;
        }

        await using var db = Baglam();
        var kayit = await db.VeriAnahtarlari.AsNoTracking()
            .Where(k => k.TenantId == tenantId && k.Aktif)
            .OrderByDescending(k => k.Surum)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false)
            ?? await OlusturAsync(db, tenantId, ct).ConfigureAwait(false);
        deger = (kayit.Surum, await AcAsync(kayit, ct).ConfigureAwait(false));
        onbellek.Koy(anahtar, deger);
        onbellek.Koy($"surum:{tenantId:N}:{kayit.Surum}", deger.Item2);
        return deger;
    }

    public async Task<byte[]> SurumAsync(Guid? tenantId, int surum, CancellationToken ct)
    {
        if (tenantId is null)
        {
            return sistem.Al(surum);
        }

        var anahtar = $"surum:{tenantId:N}:{surum}";
        if (onbellek.Al<byte[]>(anahtar, out var deger) && deger is not null)
        {
            return deger;
        }

        await using var db = Baglam();
        var kayit = await db.VeriAnahtarlari.AsNoTracking()
            .FirstOrDefaultAsync(k => k.TenantId == tenantId && k.Surum == surum, ct).ConfigureAwait(false)
            ?? throw new GizliVeriException("Şifreli verinin anahtarı bulunamadı.");
        deger = await AcAsync(kayit, ct).ConfigureAwait(false);
        onbellek.Koy(anahtar, deger);
        return deger;
    }

    /// <summary>Sistem anahtarlarını yükler; hiç yoksa ilkini oluşturur. Uygulama açılışında çağrılır.</summary>
    public async Task SistemAnahtarlariniYukleAsync(CancellationToken ct)
    {
        await using var db = Baglam();
        var kayitlar = await db.VeriAnahtarlari.AsNoTracking().Where(k => k.TenantId == null).ToListAsync(ct).ConfigureAwait(false);
        if (kayitlar.Count == 0)
        {
            kayitlar.Add(await OlusturAsync(db, null, ct).ConfigureAwait(false));
        }

        foreach (var k in kayitlar)
        {
            sistem.Ekle(k.Surum, await AcAsync(k, ct).ConfigureAwait(false), k.Aktif);
        }
    }

    /// <summary>Yeni bir anahtar sürümü oluşturur ve aktif yapar; eski sürümler okuma için kalır.</summary>
    public async Task<int> YeniSurumAsync(Guid? tenantId, CancellationToken ct)
    {
        await using var db = Baglam();
        var kayit = await OlusturAsync(db, tenantId, ct).ConfigureAwait(false);
        if (tenantId is null)
        {
            sistem.Ekle(kayit.Surum, await AcAsync(kayit, ct).ConfigureAwait(false), aktif: true);
        }
        else
        {
            onbellek.Unut($"aktif:{tenantId:N}");
        }

        return kayit.Surum;
    }

    /// <summary>Görünen tüm veri anahtarlarını kasanın güncel ana anahtar sürümüyle yeniden sarar.</summary>
    public async Task<int> YenidenSarAsync(Guid? tenantId, CancellationToken ct)
    {
        await using var db = Baglam();
        var kayitlar = await db.VeriAnahtarlari.Where(k => k.TenantId == tenantId).ToListAsync(ct).ConfigureAwait(false);
        foreach (var k in kayitlar)
        {
            KasaUyumu(k);
            k.YenidenSarildi(await kasa.YenidenSarAsync(k.SariliAnahtar, ct).ConfigureAwait(false));
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return kayitlar.Count;
    }

    private async Task<VeriAnahtari> OlusturAsync(DorukDbContext db, Guid? tenantId, CancellationToken ct)
    {
        var acik = RandomNumberGenerator.GetBytes(GizliVeriBicimi.AnahtarBoyu);
        try
        {
            var sarili = await kasa.SarAsync(acik, ct).ConfigureAwait(false);
            for (var deneme = 0; ; deneme++)
            {
                var mevcut = await db.VeriAnahtarlari.Where(k => k.TenantId == tenantId).ToListAsync(ct).ConfigureAwait(false);
                foreach (var eski in mevcut.Where(k => k.Aktif))
                {
                    eski.Pasiflestir();
                }

                var yeni = new VeriAnahtari(tenantId, mevcut.Count == 0 ? 1 : mevcut.Max(k => k.Surum) + 1, kasa.Tur, sarili, saat.GetUtcNow());
                db.VeriAnahtarlari.Add(yeni);
                try
                {
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    return yeni;
                }
                catch (DbUpdateException e) when (deneme < 3 && e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                {
                    // Aynı anda başka bir istek de anahtar oluşturdu: onunkini kullan.
                    db.ChangeTracker.Clear();
                    var olusan = await db.VeriAnahtarlari.AsNoTracking()
                        .Where(k => k.TenantId == tenantId && k.Aktif)
                        .OrderByDescending(k => k.Surum)
                        .FirstOrDefaultAsync(ct).ConfigureAwait(false);
                    if (olusan is not null)
                    {
                        return olusan;
                    }
                }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(acik);
        }
    }

    private async Task<byte[]> AcAsync(VeriAnahtari k, CancellationToken ct)
    {
        KasaUyumu(k);
        var acik = await kasa.AcAsync(k.SariliAnahtar, ct).ConfigureAwait(false);
        return acik.Length == GizliVeriBicimi.AnahtarBoyu ? acik : throw new GizliVeriException("Veri anahtarı beklenen uzunlukta değil.");
    }

    private void KasaUyumu(VeriAnahtari k)
    {
        if (k.KasaTuru != kasa.Tur)
        {
            throw new GizliVeriException($"Veri anahtarı '{k.KasaTuru}' kasasıyla sarılmış; yapılandırılan kasa '{kasa.Tur}'.");
        }
    }

    private DorukDbContext Baglam() => new(secenekler, tenant);
}
