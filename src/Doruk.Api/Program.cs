using System.Reflection;
using Doruk.Api.Hosting;
using Doruk.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Serilog;
using Serilog.Formatting.Compact;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(new RenderedCompactJsonFormatter())
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // IIS altında çalışırken in-process barındırma kullanılır; Docker'da Kestrel.
    builder.Services.AddSerilog((services, configuration) => configuration
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Uygulama", "Doruk.Api")
        .WriteTo.Console(new RenderedCompactJsonFormatter()));

    builder.Services.AddProblemDetails();
    builder.Services.AddOpenApi("v1");
    builder.Services.AddInfrastructure(builder.Configuration);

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

    app.UseForwardedHeaders();
    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseSerilogRequestLogging(options =>
        options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} → {StatusCode} ({Elapsed:0} ms)");
    app.UseMiddleware<SecurityHeadersMiddleware>();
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

    var v1 = app.MapGroup("/api/v1").WithTags("Sistem");
    v1.MapGet("/sistem/surum", (IHostEnvironment env) => TypedResults.Ok(new SurumBilgisi(
            Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0",
            env.EnvironmentName)))
        .WithName("SistemSurum")
        .WithSummary("Uygulama sürümünü ve çalışma ortamını döner.");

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
