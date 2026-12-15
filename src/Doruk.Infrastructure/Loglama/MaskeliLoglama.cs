using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Hosting;
using Serilog.Formatting;
using Serilog.Formatting.Compact;

namespace Doruk.Infrastructure.Loglama;

/// <summary>
/// Log olayının özelliklerini maskeler: adı hassas olan özelliklerin değeri tamamen gizlenir, diğer metin
/// değerlerinde içerik maskesi uygulanır (iç içe nesneler ve listeler dahil).
/// </summary>
public sealed class HassasAlanZenginlestirici : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        foreach (var (ad, deger) in logEvent.Properties.ToList())
        {
            var yeni = LogMaskeleyici.HassasAlan(ad) ? new ScalarValue(LogMaskeleyici.Maske) : Maskele(deger);
            if (!ReferenceEquals(yeni, deger))
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(ad, yeni));
            }
        }
    }

    internal static LogEventPropertyValue Maskele(LogEventPropertyValue deger) => deger switch
    {
        ScalarValue { Value: string s } when LogMaskeleyici.Maskele(s) is var m && !string.Equals(m, s, StringComparison.Ordinal) => new ScalarValue(m),
        StructureValue sv => new StructureValue(
            sv.Properties.Select(p => new LogEventProperty(p.Name, LogMaskeleyici.HassasAlan(p.Name) ? new ScalarValue(LogMaskeleyici.Maske) : Maskele(p.Value))),
            sv.TypeTag),
        SequenceValue q => new SequenceValue(q.Elements.Select(Maskele)),
        DictionaryValue d => new DictionaryValue(d.Elements.Select(e => new KeyValuePair<ScalarValue, LogEventPropertyValue>(
            e.Key,
            e.Key.Value is string k && LogMaskeleyici.HassasAlan(k) ? new ScalarValue(LogMaskeleyici.Maske) : Maskele(e.Value)))),
        _ => deger,
    };
}

/// <summary>
/// Satır satır JSON çıktısı (<see cref="RenderedCompactJsonFormatter"/>) üretir ve yazmadan önce tüm satıra içerik
/// maskesi uygular. Böylece istisna mesajları ve yığın izleri de maskelenir.
/// </summary>
public sealed class MaskeliJsonFormatter : ITextFormatter
{
    private readonly RenderedCompactJsonFormatter ic = new();

    public void Format(LogEvent logEvent, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        using var tampon = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        ic.Format(logEvent, tampon);
        output.Write(LogMaskeleyici.Maskele(tampon.ToString()));
    }
}

/// <summary>API ve Worker için ortak Serilog yapılandırması.</summary>
public static class DorukLoglama
{
    /// <summary>Açılışta, yapılandırma okunmadan önce kullanılan geçici logger.</summary>
    public static ReloadableLogger BaslangicLogger() => new LoggerConfiguration()
        .Enrich.With<HassasAlanZenginlestirici>()
        .WriteTo.Console(new MaskeliJsonFormatter())
        .CreateBootstrapLogger();

    /// <summary>
    /// Yapılandırmadan okunan ayarlar + DI'daki ek hedefler (<see cref="ILogEventSink"/>) + maskeli konsol çıktısı.
    /// Maskeleme zenginleştiricisi en son eklenir; diğer zenginleştiricilerin eklediği özellikler de maskelenir.
    /// <c>Loglama:Klasor</c> tanımlıysa (Windows hizmeti kurulumu) aynı maskeli biçimle günlük dosyalara da yazılır,
    /// 30 gün saklanır.
    /// </summary>
    public static LoggerConfiguration Yapilandir(LoggerConfiguration c, IConfiguration configuration, IServiceProvider services, string uygulama)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(configuration);
        var klasor = configuration["Loglama:Klasor"];
        if (!string.IsNullOrWhiteSpace(klasor))
        {
            c = c.WriteTo.File(new MaskeliJsonFormatter(), Path.Combine(klasor, uygulama.ToLowerInvariant() + "-.log"),
                rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30, shared: true);
        }

        return c
            .ReadFrom.Configuration(configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Uygulama", uygulama)
            .Enrich.With<HassasAlanZenginlestirici>()
            .WriteTo.Console(new MaskeliJsonFormatter());
    }
}
