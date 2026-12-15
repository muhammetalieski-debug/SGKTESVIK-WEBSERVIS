using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Doruk.Api.Tests;

/// <summary>Veritabanı olmadan, geliştirme ortamında API'yi bellekte ayağa kaldırır.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Doruk", string.Empty);
    }
}
