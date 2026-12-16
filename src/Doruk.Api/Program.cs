using System.Reflection;
using System.Text.Json.Serialization;
using Doruk.Api.Endpoints;
using Doruk.Api.Guvenlik;
using Doruk.Api.Hosting;
using Doruk.Application;
using Doruk.Infrastructure;
using Doruk.Infrastructure.Loglama;
using Doruk.Integration.Sgk;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Serilog;

Log.Logger = DorukLoglama.BaslangicLogger();

try
{
    // Windows hizmeti olarak çalışırken içerik kökü (wwwroot, appsettings) uygulama klasörüdür.
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions
    {
        Args = args,
        ContentRootPath = Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
    });
    builder.Services.AddWindowsService(options => options.ServiceName = "Doruk Api");

    // IIS altında çalışırken in-process barındırma kullanılır; Docker'da Kestrel; tek bilgisayar kurulumunda Windows hizmeti.
    // Tüm log çıktısı maskelenir: şifre, TC kimlik numarası, belirteç vb. (bkz. LogMaskeleyici).
    builder.Services.AddSerilog((services, configuration) =>
        DorukLoglama.Yapilandir(configuration, builder.Configuration, services, "Doruk.Api"));

    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<DorukExceptionHandler>();
    builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
    builder.Services.AddOpenApi("v1");
    builder.Services.AddDorukGuvenlik(builder.Configuration, builder.Environment);
    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddDorukSgk(builder.Configuration);

    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        // Güvenilen ters vekil adresleri yapılandırmadan gelir; boşsa yalnızca yerel vekil kabul edilir.
        foreach (var proxy in builder.Configuration.GetSection("Guvenlik:GuvenilenVekiller").Get<string[]>() ?? [])
        {
            options.KnownProxies.Add(System.Net.IPAddress.Parse(proxy));
        }
    });

    builder.Services.AddHsts(options =>
    {
        options.MaxAge = TimeSpan.FromDays(365);
        options.IncludeSubDomains = true;
    });

    var app = builder.Build();

    if (app.Configuration.GetValue<bool>("Veritabani:OtomatikMigration"))
    {
        await Doruk.Infrastructure.DependencyInjection.MigrateDatabaseAsync(app.Configuration).ConfigureAwait(false);
    }

    Doruk.Infrastructure.Kasa.KasaBaslatici.Dogrula(app.Services);
    await Doruk.Infrastructure.Kasa.KasaBaslatici.CalistirAsync(app.Services).ConfigureAwait(false);
    await Doruk.Infrastructure.Kimlik.IlkYoneticiKurulumu.CalistirAsync(app.Services).ConfigureAwait(false);

    // Mevzuat parametre tablosu ve teşvik kataloğu: yalnızca eksik satırlar eklenir (kullanıcı değerleri korunur).
    if (!string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Doruk")))
    {
        await using var tohumKapsami = app.Services.CreateAsyncScope();
        await tohumKapsami.ServiceProvider.GetRequiredService<Doruk.Application.Tesvik.MevzuatService>().TohumlaAsync(CancellationToken.None).ConfigureAwait(false);
    }

    app.UseForwardedHeaders();
    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseSerilogRequestLogging(options =>
        options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} → {StatusCode} ({Elapsed:0} ms)");
    app.UseMiddleware<SecurityHeadersMiddleware>();
    // İstisna işleyicisinin dışında: hizmetlerin ForbiddenException'ı 403'e çevrildikten sonra da görülür.
    app.UseMiddleware<ErisimReddiDenetimiMiddleware>();
    app.UseExceptionHandler();
    app.UseStatusCodePages();

    if (!app.Environment.IsDevelopment())
    {
        app.UseHsts();
    }

    if (app.Configuration.GetValue("Guvenlik:HttpsYonlendirme", defaultValue: !app.Environment.IsDevelopment()))
    {
        app.UseHttpsRedirection();
    }

    // Web arayüzü (web/ derlemesi wwwroot'a kopyalanmışsa) aynı kökenden sunulur; ayrı CORS gerekmez.
    var arayuzVar = File.Exists(Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "index.html"));
    if (arayuzVar)
    {
        app.UseDefaultFiles();
        app.UseStaticFiles();
    }

    app.UseMiddleware<CsrfKorumasiMiddleware>();
    app.UseAuthentication();
    app.UseAuthorization();

    if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Acik"))
    {
        app.MapOpenApi("/openapi/{documentName}.json");
    }

    // Canlılık: süreç ayakta mı (bağımlılık denetimi yok). Hazırlık: veritabanı vb. erişilebilir mi.
    app.MapHealthChecks("/health/live", new HealthCheckOptions
    {
        Predicate = _ => false,
        ResponseWriter = HealthResponseWriter.WriteAsync,
    });
    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        ResponseWriter = HealthResponseWriter.WriteAsync,
    });

    var v1 = app.MapGroup("/api/v1");
    v1.MapGet("/sistem/surum", (IHostEnvironment env) => TypedResults.Ok(new SurumBilgisi(
            Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0",
            env.EnvironmentName)))
        .WithName("SistemSurum")
        .WithTags("Sistem")
        .WithSummary("Uygulama sürümünü ve çalışma ortamını döner.");

    v1.MapAuthEndpoints();
    v1.MapKullaniciEndpoints();
    v1.MapKiraciEndpoints();
    v1.MapSirketEndpoints();
    v1.MapIsyeriEndpoints();
    v1.MapSgkKimlikEndpoints();
    v1.MapKasaEndpoints();
    v1.MapDenetimEndpoints();
    v1.MapSgkBaglantiEndpoints();
    v1.MapBildirimEndpoints();
    v1.MapIceAktarmaEndpoints();
    v1.MapViziteEndpoints();
    v1.MapPanelEndpoints();
    v1.MapTesvikEndpoints();

    if (arayuzVar)
    {
        // Tek sayfalı uygulama: /api ve /health dışındaki bilinmeyen yollar index.html'e düşer.
        app.MapFallbackToFile("{*yol:nonfile}", "index.html").AllowAnonymous();
        app.MapFallback("/api/{**yol}", () => Results.NotFound()).AllowAnonymous();
    }

    await app.RunAsync().ConfigureAwait(false);
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Doruk.Api beklenmeyen şekilde sonlandı");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync().ConfigureAwait(false);
}

/// <summary>Sürüm uç noktasının yanıtı.</summary>
/// <param name="Surum">Derleme sürümü.</param>
/// <param name="Ortam">Çalışma ortamı (Development, Staging, Production).</param>
internal sealed record SurumBilgisi(string Surum, string Ortam);

/// <summary>Entegrasyon testlerinde <c>WebApplicationFactory</c> için.</summary>
public partial class Program;
