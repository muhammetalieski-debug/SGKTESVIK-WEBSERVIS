using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Doruk.IntegrationTests;

public sealed class DorukApiFactory(PostgresFixture pg) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Doruk", pg.AppConnectionString);
        builder.UseSetting("ConnectionStrings:DorukAdmin", pg.AdminConnectionString);
        builder.UseSetting("Kasa:Saglayici", "Yerel");
        builder.UseSetting("Kasa:Yerel:Anahtar", pg.KasaAnahtari);
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(TestAuthHandler.Sema)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.Sema, null);
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = TestAuthHandler.Sema;
                o.DefaultAuthenticateScheme = TestAuthHandler.Sema;
                o.DefaultChallengeScheme = TestAuthHandler.Sema;
            });
        });
    }

    public HttpClient Istemci(Guid? tenant, params string[] roller)
    {
        var c = CreateClient();
        c.DefaultRequestHeaders.Add(Doruk.Api.Guvenlik.CsrfKorumasiMiddleware.Baslik, "1");
        if (roller.Length > 0)
        {
            c.DefaultRequestHeaders.Add(TestAuthHandler.RolBaslik, string.Join(',', roller));
        }

        if (tenant is { } t)
        {
            c.DefaultRequestHeaders.Add(TestAuthHandler.TenantBaslik, t.ToString());
        }

        return c;
    }
}
