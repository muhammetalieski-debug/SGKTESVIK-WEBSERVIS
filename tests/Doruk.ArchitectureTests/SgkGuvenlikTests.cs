using System.Reflection;
using Doruk.Application.Sgk;

namespace Doruk.ArchitectureTests;

/// <summary>
/// P6 güvenlik kuralı: bağlantı testi istemcisi yalnızca giriş dener. SGK'ya veri gönderen (YAZMA) hiçbir metot
/// bu sözleşmeye veya uygulamalarına eklenemez; yeni bir yetenek ayrı sözleşme ve onaylı plan gerektirir.
/// </summary>
public sealed class SgkGuvenlikTests
{
    private static readonly string[] IzinliMetotlar = [nameof(ISgkBaglantiIstemcisi.GirisDeneAsync)];

    [Fact]
    public void Baglanti_istemcisi_sozlesmesi_yalnizca_giris_metodu_icerir()
    {
        var metotlar = typeof(ISgkBaglantiIstemcisi).GetMethods().Where(m => !m.IsSpecialName).Select(m => m.Name);
        Assert.Equal(IzinliMetotlar, metotlar);
    }

    [Fact]
    public void Vizite_okuyucusu_yalnizca_okuma_metodu_icerir_ve_yazma_metodu_cagirmaz()
    {
        var metotlar = typeof(Application.Vizite.ISgkViziteOkuyucu).GetMethods().Where(m => !m.IsSpecialName).Select(m => m.Name);
        Assert.Equal(["AcikRaporlariOkuAsync"], metotlar);

        // SGK'ya veri gönderen Vizite metotlarının adı entegrasyon katmanında hiçbir metin sabitinde geçmemeli.
        string[] yazmaMetotlari = ["raporOnay", "raporOkunduKapat", "personelimDegildir", "onaylIptal", "manuelCalismazlik", "isverenIletisimBilgileri", "hasIsKazSorguKapat"];
        var dll = File.ReadAllBytes(Integration.Sgk.AssemblyReference.Assembly.Location);
        var metin = System.Text.Encoding.Unicode.GetString(dll);
        foreach (var y in yazmaMetotlari)
        {
            Assert.DoesNotContain(y, metin, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Entegrasyon_katmanindaki_baglanti_istemcileri_baska_genel_metot_acmaz()
    {
        var istemciler = Integration.Sgk.AssemblyReference.Assembly.GetTypes()
            .Where(t => typeof(ISgkBaglantiIstemcisi).IsAssignableFrom(t) && !t.IsInterface);
        foreach (var t in istemciler)
        {
            var fazla = t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName && !IzinliMetotlar.Contains(m.Name))
                .Select(m => m.Name)
                .ToList();
            Assert.True(fazla.Count == 0, $"{t.Name} izin verilmeyen genel metotlar içeriyor: {string.Join(", ", fazla)}");
        }
    }
}
