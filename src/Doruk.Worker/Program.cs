using Doruk.Application;
using Doruk.Infrastructure;
using Doruk.Infrastructure.Loglama;
using Doruk.Integration.Sgk;
using Doruk.Worker;
using Serilog;

Log.Logger = DorukLoglama.BaslangicLogger();

try
{
    // Windows hizmeti olarak çalışırken içerik kökü (appsettings) uygulama klasörüdür.
    var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        Args = args,
        ContentRootPath = Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
    });

    // Windows Server'da Windows Hizmeti olarak, Docker'da konsol süreci olarak çalışır.
    builder.Services.AddWindowsService(options => options.ServiceName = "Doruk Worker");

    // Tüm log çıktısı maskelenir: şifre, TC kimlik numarası, belirteç vb. (bkz. LogMaskeleyici).
    builder.Services.AddSerilog((services, configuration) =>
        DorukLoglama.Yapilandir(configuration, builder.Configuration, services, "Doruk.Worker"));

    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddDorukSgk(builder.Configuration);
    builder.Services.AddHostedService<HeartbeatService>();
    if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("Doruk")))
    {
        builder.Services.AddSingleton<Doruk.Infrastructure.Denetim.GunlukBakim>();
        builder.Services.AddHostedService<BakimService>();
        builder.Services.AddHostedService<ViziteSorguArkaPlan>();
    }

    await builder.Build().RunAsync().ConfigureAwait(false);
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Doruk.Worker beklenmeyen şekilde sonlandı");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync().ConfigureAwait(false);
}
