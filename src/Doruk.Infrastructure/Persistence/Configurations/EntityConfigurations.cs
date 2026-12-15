using Doruk.Domain.Bildirimler;
using Doruk.Domain.Denetim;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Kiracilar;
using Doruk.Domain.Kullanicilar;
using Doruk.Domain.Sgk;
using Doruk.Domain.Vizite;
using Doruk.Infrastructure.Kasa;
using Doruk.Infrastructure.Kimlik;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Doruk.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.ToTable("tenants");
        b.HasKey(x => x.Id);
        b.Property(x => x.Ad).HasMaxLength(Tenant.AdMaxLength).IsRequired();
        b.Property(x => x.Tip).HasConversion<short>();
        b.Property(x => x.Surum).IsRowVersion();
        b.Property(x => x.TotpZorunlu).HasDefaultValue(false);
    }
}

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> b)
    {
        b.ToTable("companies");
        b.HasKey(x => x.Id);
        b.Property(x => x.Unvan).HasMaxLength(Company.UnvanMaxLength).IsRequired();
        b.Property(x => x.VergiNo).HasMaxLength(11).IsFixedLength(false).IsRequired();
        b.Property(x => x.Surum).IsRowVersion();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.VergiNo }).IsUnique();
        // İşyeri → şirket yabancı anahtarı kiracı kimliğini de içerir: işyeri başka kiracının şirketine bağlanamaz.
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
    }
}

internal sealed class WorkplaceConfiguration : IEntityTypeConfiguration<Workplace>
{
    public void Configure(EntityTypeBuilder<Workplace> b)
    {
        b.ToTable("workplaces");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.Sicil);
        b.Property(x => x.SicilNo).HasMaxLength(SicilNo.Uzunluk).IsRequired();
        b.Property(x => x.MuhtasarAnahtari).HasMaxLength(17).IsRequired();
        b.Property(x => x.Unvan).HasMaxLength(Workplace.UnvanMaxLength).IsRequired();
        b.Property(x => x.Surum).IsRowVersion();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Company>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CompanyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.SicilNo }).IsUnique();
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.MuhtasarAnahtari });
    }
}

internal sealed class IsyeriYetkisiConfiguration : IEntityTypeConfiguration<IsyeriYetkisi>
{
    public void Configure(EntityTypeBuilder<IsyeriYetkisi> b)
    {
        b.ToTable("user_workplace_grants");
        b.HasKey(x => new { x.KullaniciId, x.IsyeriId });
        b.Ignore(x => x.Izinler);
        b.Property(x => x.KullaniciId).HasColumnName("user_id");
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.Sorgu).HasColumnName("can_query");
        b.Property(x => x.Yazma).HasColumnName("can_write");
        b.Property(x => x.Onay).HasColumnName("can_approve");
        b.HasOne<Workplace>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.IsyeriId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Kullanici>().WithMany()
            .HasForeignKey(x => x.KullaniciId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.IsyeriId });
    }
}

internal sealed class KullaniciConfiguration : IEntityTypeConfiguration<Kullanici>
{
    public void Configure(EntityTypeBuilder<Kullanici> b)
    {
        b.ToTable("users");
        b.Property(x => x.AdSoyad).HasMaxLength(Kullanici.AdSoyadMaxLength).IsRequired();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.TenantId);
    }
}

internal sealed class KimlikTablolari :
    IEntityTypeConfiguration<Rol>,
    IEntityTypeConfiguration<IdentityUserRole<Guid>>,
    IEntityTypeConfiguration<IdentityUserClaim<Guid>>,
    IEntityTypeConfiguration<IdentityUserLogin<Guid>>,
    IEntityTypeConfiguration<IdentityUserToken<Guid>>,
    IEntityTypeConfiguration<IdentityRoleClaim<Guid>>,
    IEntityTypeConfiguration<DataProtectionKey>
{
    public void Configure(EntityTypeBuilder<Rol> builder) => builder.ToTable("roles");

    public void Configure(EntityTypeBuilder<IdentityUserRole<Guid>> builder) => builder.ToTable("user_roles");

    public void Configure(EntityTypeBuilder<IdentityUserClaim<Guid>> builder) => builder.ToTable("user_claims");

    public void Configure(EntityTypeBuilder<IdentityUserLogin<Guid>> builder) => builder.ToTable("user_logins");

    public void Configure(EntityTypeBuilder<IdentityUserToken<Guid>> builder) => builder.ToTable("user_tokens");

    public void Configure(EntityTypeBuilder<IdentityRoleClaim<Guid>> builder) => builder.ToTable("role_claims");

    public void Configure(EntityTypeBuilder<DataProtectionKey> builder) => builder.ToTable("data_protection_keys");
}

internal sealed class IsyeriSgkKimligiConfiguration : IEntityTypeConfiguration<IsyeriSgkKimligi>
{
    public void Configure(EntityTypeBuilder<IsyeriSgkKimligi> b)
    {
        b.ToTable("workplace_sgk_credentials");
        b.HasKey(x => x.IsyeriId);
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.KullaniciAdi).HasColumnName("username_enc");
        b.Property(x => x.KullaniciAdiSonHaneler).HasColumnName("username_last_digits").HasMaxLength(2).IsFixedLength();
        b.Property(x => x.EkKullaniciKodu).HasColumnName("extra_user_code_enc");
        b.Property(x => x.SistemSifresi).HasColumnName("system_password_enc");
        b.Property(x => x.IsyeriSifresi).HasColumnName("workplace_password_enc");
        b.Property(x => x.ViziteSifresi).HasColumnName("vizite_password_enc");
        b.Property(x => x.GuncelleyenKullaniciId).HasColumnName("updated_by");
        b.Property(x => x.GuncellemeZamani).HasColumnName("updated_at");
        b.Property(x => x.SonTestZamani).HasColumnName("last_test_at");
        b.Property(x => x.SonTestSonucu).HasColumnName("last_test_result").HasMaxLength(200);
        b.Property(x => x.Surum).IsRowVersion();
        b.HasOne<Workplace>().WithOne()
            .HasForeignKey<IsyeriSgkKimligi>(x => new { x.TenantId, x.IsyeriId })
            .HasPrincipalKey<Workplace>(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class DenetimKaydiConfiguration : IEntityTypeConfiguration<DenetimKaydi>
{
    public void Configure(EntityTypeBuilder<DenetimKaydi> b)
    {
        b.ToTable("audit_log");
        b.HasKey(x => x.Id);
        b.Property(x => x.KullaniciId).HasColumnName("user_id");
        b.Property(x => x.Islem).HasColumnName("action").HasMaxLength(DenetimKaydi.IslemMaxLength).IsRequired();
        b.Property(x => x.HedefTur).HasColumnName("target_type").HasMaxLength(DenetimKaydi.HedefMaxLength).IsRequired();
        b.Property(x => x.HedefId).HasColumnName("target_id").HasMaxLength(DenetimKaydi.HedefMaxLength);
        b.Property(x => x.AyrintiJson).HasColumnName("details").HasColumnType("jsonb");
        b.Property(x => x.Zaman).HasColumnName("occurred_at");
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.Sonuc).HasColumnName("result").HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.IpAdresi).HasColumnName("ip_address").HasMaxLength(DenetimKaydi.IpMaxLength);
        b.Property(x => x.KorelasyonId).HasColumnName("correlation_id").HasMaxLength(DenetimKaydi.KorelasyonMaxLength);
        // Zincirdeki sıra numarası veritabanı tetikleyicisince atanır; uygulamanın gönderdiği değer (0) yok sayılır.
        // Bilerek "üretilen değer" olarak işaretlenmez: INSERT ... RETURNING, giriş akışında (kiracı henüz
        // bilinmezken) okuma politikasına takılırdı.
        b.Property(x => x.Sira).HasColumnName("seq").ValueGeneratedNever();
        b.HasIndex(x => new { x.TenantId, x.Zaman });
        b.HasIndex(x => new { x.TenantId, x.Sira }).IsUnique().AreNullsDistinct(false);
    }
}

internal sealed class SgkCagriKaydiConfiguration : IEntityTypeConfiguration<SgkCagriKaydi>
{
    public void Configure(EntityTypeBuilder<SgkCagriKaydi> b)
    {
        b.ToTable("sgk_call_logs");
        b.HasKey(x => x.Id);
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.Servis).HasColumnName("service").HasMaxLength(SgkCagriKaydi.ServisMaxLength).IsRequired();
        b.Property(x => x.Islem).HasColumnName("operation").HasMaxLength(SgkCagriKaydi.IslemMaxLength).IsRequired();
        b.Property(x => x.Baslangic).HasColumnName("started_at");
        b.Property(x => x.SureMs).HasColumnName("duration_ms");
        b.Property(x => x.HttpDurum).HasColumnName("http_status");
        b.Property(x => x.SgkHataKodu).HasColumnName("sgk_error_code").HasMaxLength(SgkCagriKaydi.HataKoduMaxLength);
        b.Property(x => x.Basarili).HasColumnName("success");
        b.Property(x => x.Istek).HasColumnName("request_masked").HasMaxLength(SgkCagriKaydi.GovdeMaxLength);
        b.Property(x => x.Yanit).HasColumnName("response_masked").HasMaxLength(SgkCagriKaydi.GovdeMaxLength);
        b.Property(x => x.KorelasyonId).HasColumnName("correlation_id").HasMaxLength(DenetimKaydi.KorelasyonMaxLength);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        // Saklama süresi silmesi ve firma bazlı listeleme için.
        b.HasIndex(x => x.Baslangic);
        b.HasIndex(x => new { x.TenantId, x.Baslangic });
    }
}

internal sealed class VeriAnahtariConfiguration : IEntityTypeConfiguration<VeriAnahtari>
{
    public void Configure(EntityTypeBuilder<VeriAnahtari> b)
    {
        b.ToTable("data_keys");
        b.HasKey(x => x.Id);
        b.Property(x => x.Surum).HasColumnName("version");
        b.Property(x => x.KasaTuru).HasColumnName("vault_type").HasMaxLength(20).IsRequired();
        b.Property(x => x.SariliAnahtar).HasColumnName("wrapped_key").IsRequired();
        b.Property(x => x.Aktif).HasColumnName("active");
        b.Property(x => x.OlusturmaZamani).HasColumnName("created_at");
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        // Sistem anahtarı (tenant_id boş) için de sürüm tekil olmalı.
        b.HasIndex(x => new { x.TenantId, x.Surum }).IsUnique().AreNullsDistinct(false);
    }
}

internal sealed class SgkBaglantiDurumuConfiguration : IEntityTypeConfiguration<SgkBaglantiDurumu>
{
    public void Configure(EntityTypeBuilder<SgkBaglantiDurumu> b)
    {
        b.ToTable("sgk_connection_status");
        b.HasKey(x => new { x.IsyeriId, x.Servis });
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.Servis).HasColumnName("service").HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.SonDenemeZamani).HasColumnName("last_attempt_at");
        b.Property(x => x.SonSonuc).HasColumnName("last_result").HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.SonSgkHataKodu).HasColumnName("last_sgk_error_code").HasMaxLength(SgkHataKodu.KodMaxLength);
        b.Property(x => x.ArdisikHataliKimlik).HasColumnName("consecutive_auth_failures");
        b.Property(x => x.KilitZamani).HasColumnName("halted_at");
        b.Property(x => x.Surum).IsRowVersion();
        b.HasOne<Workplace>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.IsyeriId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SgkHataKoduConfiguration : IEntityTypeConfiguration<SgkHataKodu>
{
    public void Configure(EntityTypeBuilder<SgkHataKodu> b)
    {
        b.ToTable("sgk_error_codes");
        b.HasKey(x => new { x.Servis, x.Kod });
        b.Ignore(x => x.Tanimsiz);
        b.Property(x => x.Servis).HasColumnName("service").HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Kod).HasColumnName("code").HasMaxLength(SgkHataKodu.KodMaxLength);
        b.Property(x => x.Mesaj).HasColumnName("message").HasMaxLength(SgkHataKodu.MesajMaxLength);
        b.Property(x => x.Kaynak).HasColumnName("source").HasMaxLength(SgkHataKodu.KaynakMaxLength);
        b.Property(x => x.IlkGorulme).HasColumnName("first_seen_at");
    }
}

internal sealed class BildirimConfiguration : IEntityTypeConfiguration<Bildirim>
{
    public void Configure(EntityTypeBuilder<Bildirim> b)
    {
        b.ToTable("notifications");
        b.HasKey(x => x.Id);
        b.Property(x => x.KullaniciId).HasColumnName("user_id");
        b.Property(x => x.Tur).HasColumnName("type").HasMaxLength(Bildirim.TurMaxLength).IsRequired();
        b.Property(x => x.Baslik).HasColumnName("title").HasMaxLength(Bildirim.BaslikMaxLength).IsRequired();
        b.Property(x => x.Mesaj).HasColumnName("message").HasMaxLength(Bildirim.MesajMaxLength).IsRequired();
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.OlusturmaZamani).HasColumnName("created_at");
        b.Property(x => x.OkunmaZamani).HasColumnName("read_at");
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Kullanici>().WithMany().HasForeignKey(x => x.KullaniciId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.KullaniciId, x.OlusturmaZamani });
    }
}

internal sealed class ViziteRaporuConfiguration : IEntityTypeConfiguration<ViziteRaporu>
{
    public void Configure(EntityTypeBuilder<ViziteRaporu> b)
    {
        b.ToTable("vizite_reports");
        b.HasKey(x => x.Id);
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.MedulaRaporId).HasColumnName("medula_report_id").HasMaxLength(ViziteRaporu.KisaMetinMaxLength).IsRequired();
        b.Property(x => x.RaporTakipNo).HasColumnName("report_tracking_no").HasMaxLength(ViziteRaporu.KisaMetinMaxLength);
        b.Property(x => x.RaporSiraNo).HasColumnName("report_seq_no").HasMaxLength(ViziteRaporu.KisaMetinMaxLength);
        b.Property(x => x.TcKimlikNo).HasColumnName("national_id_enc");
        b.Property(x => x.TcSonHaneler).HasColumnName("national_id_last_digits").HasMaxLength(2).IsFixedLength();
        b.Property(x => x.AdSoyad).HasColumnName("full_name_enc");
        b.Property(x => x.Vaka).HasColumnName("case_type");
        b.Property(x => x.VakaAdi).HasColumnName("case_name").HasMaxLength(ViziteRaporu.UzunMetinMaxLength);
        b.Property(x => x.RaporDurumu).HasColumnName("report_status").HasMaxLength(ViziteRaporu.UzunMetinMaxLength);
        b.Property(x => x.PoliklinikTarihi).HasColumnName("clinic_date");
        b.Property(x => x.AyaktaBaslama).HasColumnName("outpatient_start");
        b.Property(x => x.AyaktaBitis).HasColumnName("outpatient_end");
        b.Property(x => x.YatarakBaslama).HasColumnName("inpatient_start");
        b.Property(x => x.YatarakBitis).HasColumnName("inpatient_end");
        b.Property(x => x.IsbasiKontrol).HasColumnName("return_check_date");
        b.Property(x => x.IlkGorulme).HasColumnName("first_seen_at");
        b.Property(x => x.SonGorulme).HasColumnName("last_seen_at");
        b.HasOne<Workplace>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.IsyeriId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.IsyeriId, x.MedulaRaporId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.IsbasiKontrol });
    }
}

internal sealed class ViziteSorgusuConfiguration : IEntityTypeConfiguration<ViziteSorgusu>
{
    public void Configure(EntityTypeBuilder<ViziteSorgusu> b)
    {
        b.ToTable("vizite_queries");
        b.HasKey(x => x.Id);
        b.Property(x => x.BaslatanKullaniciId).HasColumnName("started_by");
        b.Property(x => x.Durum).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Toplam).HasColumnName("total");
        b.Property(x => x.OlusturmaZamani).HasColumnName("created_at");
        b.Property(x => x.BaslamaZamani).HasColumnName("started_at");
        b.Property(x => x.BitisZamani).HasColumnName("finished_at");
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.OlusturmaZamani });
        b.HasIndex(x => x.Durum);
    }
}

internal sealed class ViziteSorguSonucuConfiguration : IEntityTypeConfiguration<ViziteSorguSonucu>
{
    public void Configure(EntityTypeBuilder<ViziteSorguSonucu> b)
    {
        b.ToTable("vizite_query_results");
        b.HasKey(x => new { x.SorguId, x.IsyeriId });
        b.Ignore(x => x.SinirdaKaldi);
        b.Property(x => x.SorguId).HasColumnName("query_id");
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.Tamamlandi).HasColumnName("done");
        b.Property(x => x.Sonuc).HasColumnName("result").HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.SgkHataKodu).HasColumnName("sgk_error_code").HasMaxLength(50);
        b.Property(x => x.Mesaj).HasColumnName("message").HasMaxLength(500);
        b.Property(x => x.RaporSayisi).HasColumnName("report_count");
        b.Property(x => x.Zaman).HasColumnName("finished_at");
        b.HasOne<ViziteSorgusu>().WithMany().HasForeignKey(x => x.SorguId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Workplace>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.IsyeriId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
