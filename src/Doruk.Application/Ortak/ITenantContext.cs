namespace Doruk.Application.Ortak;

/// <summary>
/// İsteği yapan kullanıcının kiracı bağlamı. API'de kimlik bilgisinden (claim) okunur.
/// Kiracı kimliği yoksa kiracıya ait hiçbir satır görünmez (uygulama filtresi ve RLS).
/// </summary>
public interface ITenantContext
{
    Guid? TenantId { get; }

    bool SuperYonetici { get; }

    /// <summary>Kiracı kimliği zorunlu işlemler için; yoksa <see cref="ForbiddenException"/>.</summary>
    Guid GerekliTenantId => TenantId ?? throw new ForbiddenException("Bu işlem için bir kiracı bağlamı gerekir.");
}
