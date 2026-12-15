namespace Doruk.Application.Ortak;

/// <summary>
/// İsteği yapan kullanıcının kiracı bağlamı. API'de doğrulanmış kimlik bilgisinden (claim) okunur.
/// Kiracı kimliği yoksa kiracıya ait hiçbir satır görünmez (uygulama filtresi ve RLS).
/// </summary>
public interface ITenantContext
{
    Guid? TenantId { get; }

    bool SuperYonetici { get; }

    Guid? KullaniciId { get; }

    /// <summary>Kiracı yöneticisi ve süper yönetici, işyeri yetkisi kaydı olmadan kiracının tüm işyerlerini görür.</summary>
    bool TumIsyerleri { get; }

    /// <summary>
    /// Yalnızca giriş akışında açıktır: kullanıcı henüz doğrulanmadığı için kiracı bilinmez, kullanıcı kaydı
    /// e-postayla bulunmalıdır. RLS bu bayrakla yalnızca kullanıcı tablolarına erişim verir.
    /// </summary>
    bool KimlikIslemi { get; }

    /// <summary>Kiracı kimliği zorunlu işlemler için; yoksa <see cref="ForbiddenException"/>.</summary>
    Guid GerekliTenantId => TenantId ?? throw new ForbiddenException("Bu işlem için bir kiracı bağlamı gerekir.");
}
