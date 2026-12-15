using System.Text.Json;
using Doruk.Application.Ortak;
using Doruk.Domain.Denetim;

namespace Doruk.Application.Denetim;

/// <summary>
/// Denetim olayı. <see cref="KiraciId"/> ve <see cref="KullaniciId"/> verilmezse isteğin bağlamından alınır.
/// <see cref="Ayrinti"/> yalnızca değersiz bilgi taşımalıdır (alan adları, sayılar, roller).
/// </summary>
public sealed record DenetimOlayi(string Islem, string HedefTur, string? HedefId = null)
{
    public object? Ayrinti { get; init; }

    public Guid? IsyeriId { get; init; }

    public DenetimSonucu Sonuc { get; init; } = DenetimSonucu.Basarili;

    public Guid? KiraciId { get; init; }

    public Guid? KullaniciId { get; init; }
}

/// <summary>Denetim kaydı yazar. <see cref="Ekle"/> değişikliği iş işlemiyle aynı kayıtta (aynı SaveChanges) tutar.</summary>
public sealed class DenetimKaydedici(IDorukDbContext db, ITenantContext tenant, IIstekBaglami istek, TimeProvider saat)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Ekle(DenetimOlayi o)
    {
        ArgumentNullException.ThrowIfNull(o);
        db.DenetimKayitlari.Add(new DenetimKaydi(
            o.KiraciId ?? tenant.TenantId,
            o.KullaniciId ?? tenant.KullaniciId,
            o.Islem,
            o.HedefTur,
            o.HedefId,
            o.Ayrinti is null ? null : JsonSerializer.Serialize(o.Ayrinti, Json),
            saat.GetUtcNow(),
            o.Sonuc,
            o.IsyeriId,
            istek.IpAdresi,
            istek.KorelasyonId));
    }

    public async Task KaydetAsync(DenetimOlayi o, CancellationToken ct)
    {
        Ekle(o);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
