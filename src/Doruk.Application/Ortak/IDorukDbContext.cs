using Doruk.Domain.Bildirimler;
using Doruk.Domain.Denetim;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Kiracilar;
using Doruk.Domain.Kullanicilar;
using Doruk.Domain.Sgk;
using Doruk.Domain.Tesvik;
using Doruk.Domain.Vizite;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Ortak;

/// <summary>Uygulama katmanının veri erişim sözleşmesi. Kiracı filtresi uygulamada otomatik uygulanır.</summary>
public interface IDorukDbContext
{
    DbSet<Tenant> Tenants { get; }

    DbSet<Company> Companies { get; }

    DbSet<Workplace> Workplaces { get; }

    DbSet<IsyeriYetkisi> IsyeriYetkileri { get; }

    DbSet<IsyeriSgkKimligi> IsyeriSgkKimlikleri { get; }

    DbSet<DenetimKaydi> DenetimKayitlari { get; }

    DbSet<SgkBaglantiDurumu> SgkBaglantiDurumlari { get; }

    /// <summary>Firmalar arası ortak hata kodu sözlüğü (salt okunur; yeni kod <c>ISgkHataKodlari</c> ile eklenir).</summary>
    DbSet<SgkHataKodu> SgkHataKodlari { get; }

    DbSet<Bildirim> Bildirimler { get; }

    DbSet<ViziteRaporu> ViziteRaporlari { get; }

    DbSet<ViziteSorgusu> ViziteSorgulari { get; }

    DbSet<ViziteSorguSonucu> ViziteSorguSonuclari { get; }

    /// <summary>Tarih bazlı mevzuat parametreleri (kiracıdan bağımsız).</summary>
    DbSet<MevzuatParametresi> MevzuatParametreleri { get; }

    /// <summary>Teşvik kataloğu (kiracıdan bağımsız).</summary>
    DbSet<TesvikTanimiKaydi> TesvikTanimlari { get; }

    DbSet<Personel> Personeller { get; }

    DbSet<HizmetKaydi> HizmetKayitlari { get; }

    DbSet<IsyeriTesvikProfili> IsyeriTesvikProfilleri { get; }

    DbSet<TesvikAnalizi> TesvikAnalizleri { get; }

    DbSet<TesvikAnalizSatiri> TesvikAnalizSatirlari { get; }

    DbSet<TesvikAnalizIsyeri> TesvikAnalizIsyerleri { get; }

    DbSet<SgkBorcKaydi> SgkBorclari { get; }

    DbSet<IsKazasi> IsKazalari { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
