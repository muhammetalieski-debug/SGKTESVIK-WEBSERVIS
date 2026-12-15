namespace Doruk.Application.Denetim;

/// <summary>SGK servis çağrısının teknik bilgisi. <see cref="Istek"/> ve <see cref="Yanit"/> yazılmadan önce maskelenir.</summary>
public sealed record SgkCagrisi(
    Guid? IsyeriId,
    string Servis,
    string Islem,
    DateTimeOffset Baslangic,
    TimeSpan Sure,
    int? HttpDurum,
    string? SgkHataKodu,
    bool Basarili,
    string? Istek,
    string? Yanit)
{
    // Gövdeler şifre içerebilir; kayıt nesnesi loglanırsa gövdeler görünmez.
    public override string ToString() => $"SgkCagrisi {{ Servis = {Servis}, Islem = {Islem}, Basarili = {Basarili}, HttpDurum = {HttpDurum} }}";
}

/// <summary>SGK çağrı logu (<c>sgk_call_logs</c>). P6'daki SGK istemcisi her çağrıdan sonra yazar.</summary>
public interface ISgkCagriGunlugu
{
    Task YazAsync(SgkCagrisi cagri, CancellationToken ct);
}
