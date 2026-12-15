using Doruk.Infrastructure;
using Doruk.Worker;
using Serilog;
using Serilog.Formatting.Compact;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(new RenderedCompactJsonFormatter())
    .CreateBootstrapLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);

    // Windows Server'da Windows Hizmeti olarak, Docker'da konsol süreci olarak çalışır.
    builder.Services.AddWindowsService(options => options.ServiceName = "Doruk Worker");

    builder.Services.AddSerilog((services, configuration) => configuration
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Uygulama", "Doruk.Worker")
        .WriteTo.Console(new RenderedCompactJsonFormatter()));

    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddHostedService<HeartbeatService>();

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
