using System.Net;
using Doruk.Domain.Sgk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Doruk.Integration.Sgk;

/// <summary>
/// SGK HTTP istemcileri ve dayanıklılık hattı. Her servisin kendi hattı vardır (bir servisin arızası diğerini
/// etkilemez):
/// <list type="number">
/// <item>Toplam süre sınırı.</item>
/// <item>Yeniden deneme: en fazla 2 kez, yalnızca ağ hatası, zaman aşımı ve 502/503/504'te. HTTP 500 yeniden
/// denenmez (SOAP hataları, hatalı şifre dahil, 500 ile döner; tekrar denemek SGK hesabını kilitleyebilir).</item>
/// <item>Devre kesici: aynı hatalar sık tekrarlanırsa servis bir süre çağrılmaz.</item>
/// <item>Deneme başına zaman aşımı.</item>
/// </list>
/// </summary>
public static class SgkHttp
{
    public const int AzamiYenidenDeneme = 2;

    public static string IstemciAdi(SgkServisi servis) => $"sgk-{servis}";

    public static IServiceCollection AddDorukSgk(this IServiceCollection services, IConfiguration configuration)
    {
        var ayar = configuration.GetSection(SgkSecenekleri.Bolum).Get<SgkSecenekleri>() ?? new SgkSecenekleri();
        services.AddSingleton(ayar);
        foreach (var (servis, s) in new[] { (SgkServisi.Vizite, ayar.Vizite), (SgkServisi.IsverenSistemi, ayar.IsverenSistemi) })
        {
            services.AddHttpClient(IstemciAdi(servis), c =>
                {
                    if (s.Adres is not null)
                    {
                        c.BaseAddress = s.Adres;
                    }

                    // Süre sınırını dayanıklılık hattı uygular.
                    c.Timeout = Timeout.InfiniteTimeSpan;
                })
                .AddResilienceHandler("sgk", b => HattiKur(b, s));
        }

        services.AddScoped<Application.Sgk.ISgkBaglantiIstemcisi, ViziteBaglantiIstemcisi>();
        services.AddScoped<Application.Vizite.ISgkViziteOkuyucu, ViziteRaporOkuyucu>();
        return services;
    }

    internal static void HattiKur(ResiliencePipelineBuilder<HttpResponseMessage> b, SgkServisSecenekleri s)
    {
        b.AddTimeout(TimeSpan.FromSeconds(s.ToplamZamanAsimiSaniye));
        b.AddRetry(new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = AzamiYenidenDeneme,
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            Delay = TimeSpan.FromSeconds(1),
            ShouldHandle = a => ValueTask.FromResult(GeciciHata(a.Outcome)),
        });
        b.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = 5,
            SamplingDuration = TimeSpan.FromMinutes(1),
            BreakDuration = TimeSpan.FromSeconds(30),
            ShouldHandle = a => ValueTask.FromResult(GeciciHata(a.Outcome)),
        });
        b.AddTimeout(TimeSpan.FromSeconds(s.DenemeZamanAsimiSaniye));
    }

    /// <summary>Yeniden denenebilir hata: ağ hatası, zaman aşımı veya 502/503/504. Hatalı şifre hiçbir zaman.</summary>
    internal static bool GeciciHata(Outcome<HttpResponseMessage> o) => o switch
    {
        { Exception: HttpRequestException or TimeoutRejectedException } => true,
        { Result.StatusCode: HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout } => true,
        _ => false,
    };

    /// <summary>
    /// İsteği gönderir; ağ hatası, zaman aşımı ve açık devre istisna yerine <see cref="SgkHttpYaniti.Erisilemedi"/>
    /// olarak döner. Çağıranın iptali istisna olarak kalır.
    /// </summary>
    public static async Task<SgkHttpYaniti> GonderAsync(HttpClient http, HttpRequestMessage istek, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        try
        {
            using var yanit = await http.SendAsync(istek, ct).ConfigureAwait(false);
            var govde = await yanit.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return new SgkHttpYaniti((int)yanit.StatusCode, govde);
        }
        catch (HttpRequestException)
        {
            return SgkHttpYaniti.Erisilemedi;
        }
        catch (TimeoutRejectedException)
        {
            return SgkHttpYaniti.Erisilemedi;
        }
        catch (BrokenCircuitException)
        {
            return SgkHttpYaniti.Erisilemedi;
        }
    }
}

/// <summary>SGK'nın HTTP yanıtı; <see cref="Durum"/> boşsa SGK'ya ulaşılamamıştır.</summary>
public sealed record SgkHttpYaniti(int? Durum, string? Govde)
{
    public static readonly SgkHttpYaniti Erisilemedi = new(null, null);

    public bool Ulasildi => Durum is not null;

    public override string ToString() => $"{nameof(SgkHttpYaniti)} {{ Durum = {Durum} }}";
}
