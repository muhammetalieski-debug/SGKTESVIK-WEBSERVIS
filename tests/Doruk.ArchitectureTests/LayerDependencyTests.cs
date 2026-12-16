using System.Reflection;
using NetArchTest.Rules;

namespace Doruk.ArchitectureTests;

/// <summary>
/// Faz 0'da onaylanan katman kurallarını zorlar: iç katmanlar dış katmanlara bağımlı olamaz.
/// </summary>
public sealed class LayerDependencyTests
{
    private const string Api = "Doruk.Api";
    private const string Worker = "Doruk.Worker";
    private const string Application = "Doruk.Application";
    private const string Infrastructure = "Doruk.Infrastructure";
    private const string Integration = "Doruk.Integration.Sgk";
    private const string RuleEngine = "Doruk.RuleEngine";

    public static TheoryData<string, string[]> Kurallar => new()
    {
        { "Doruk.Domain", [Application, Infrastructure, Integration, RuleEngine, Api, Worker] },
        // Uygulama katmanı saf hesap motorunu (RuleEngine) kullanır; motor uygulamaya bağımlı olamaz.
        { Application, [Infrastructure, Integration, Api, Worker] },
        { RuleEngine, [Application, Infrastructure, Integration, Api, Worker] },
        { Integration, [Infrastructure, RuleEngine, Api, Worker] },
        { Infrastructure, [Integration, RuleEngine, Api, Worker] },
    };

    [Theory]
    [MemberData(nameof(Kurallar))]
    public void Katman_yasakli_katmanlara_bagimli_degildir(string katman, string[] yasaklar)
    {
        var assembly = Assembly.Load(katman);

        var result = Types.InAssembly(assembly)
            .ShouldNot()
            .HaveDependencyOnAny(yasaklar)
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"{katman} şu türlerde yasaklı bağımlılık içeriyor: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Domain_hicbir_altyapi_paketine_bagimli_degildir()
    {
        var result = Types.InAssembly(Assembly.Load("Doruk.Domain"))
            .ShouldNot()
            .HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Npgsql", "Microsoft.AspNetCore", "Serilog")
            .GetResult();

        Assert.True(result.IsSuccessful);
    }
}
