using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Doruk.Api.Hosting;

namespace Doruk.Api.Tests;

public sealed class HostingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/live")]
    public async Task Saglik_uclari_veritabani_olmadan_Healthy_doner(string path)
    {
        var response = await _client.GetAsync(new Uri(path, UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", json.RootElement.GetProperty("durum").GetString());
    }

    [Fact]
    public async Task Gecerli_korelasyon_kimligi_yanitta_aynen_doner()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add(CorrelationIdMiddleware.HeaderName, "test-istek_42");

        var response = await _client.SendAsync(request);

        Assert.Equal("test-istek_42", response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single());
    }

    [Theory]
    [InlineData("kotu deger")]
    [InlineData("satir\\nenjeksiyonu")]
    [InlineData("<script>")]
    public async Task Gecersiz_korelasyon_kimligi_yerine_yenisi_uretilir(string value)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.TryAddWithoutValidation(CorrelationIdMiddleware.HeaderName, value);

        var response = await _client.SendAsync(request);

        var returned = response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single();
        Assert.NotEqual(value, returned);
        Assert.True(CorrelationIdMiddleware.IsValid(returned));
    }

    [Fact]
    public async Task Guvenli_basliklar_eklenir()
    {
        var response = await _client.GetAsync(new Uri("/health/live", UriKind.Relative));

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bilinmeyen_uc_RFC7807_problem_yaniti_doner()
    {
        var response = await _client.GetAsync(new Uri("/api/v1/olmayan-uc", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Surum_ucu_ortami_doner()
    {
        var surum = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/v1/sistem/surum", UriKind.Relative));

        Assert.Equal("Development", surum.GetProperty("ortam").GetString());
        Assert.False(string.IsNullOrWhiteSpace(surum.GetProperty("surum").GetString()));
    }

    [Fact]
    public async Task OpenApi_belgesi_gelistirme_ortaminda_yayinlanir()
    {
        var response = await _client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/v1/sistem/surum", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
