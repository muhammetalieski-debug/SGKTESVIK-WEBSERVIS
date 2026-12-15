namespace Doruk.Domain.Ortak;

/// <summary>
/// Bir kiracıya ait olan her varlık bu arayüzü uygular. Bu varlıkların tablolarında <c>tenant_id</c> bulunur,
/// uygulama filtresi ve PostgreSQL satır düzeyi güvenliği (RLS) bu sütuna göre çalışır.
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}
