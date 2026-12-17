using Doruk.Domain.Isyerleri;
using Doruk.Domain.Kiracilar;
using Doruk.Domain.Tesvik;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Doruk.Infrastructure.Persistence.Configurations;

internal sealed class MevzuatParametresiConfiguration : IEntityTypeConfiguration<MevzuatParametresi>
{
    public void Configure(EntityTypeBuilder<MevzuatParametresi> b)
    {
        b.ToTable("legislation_parameters");
        b.HasKey(x => x.Id);
        b.Property(x => x.Anahtar).HasColumnName("key").HasMaxLength(MevzuatParametresi.AnahtarMaxLength).IsRequired();
        b.Property(x => x.Baslangic).HasColumnName("valid_from");
        b.Property(x => x.Bitis).HasColumnName("valid_to");
        b.Property(x => x.Deger).HasColumnName("value").HasPrecision(18, 6);
        b.Property(x => x.Dogrulama).HasColumnName("verification").HasMaxLength(20).IsRequired();
        b.Property(x => x.KaynakUrl).HasColumnName("source_url").HasMaxLength(MevzuatParametresi.MetinMaxLength);
        b.Property(x => x.Aciklama).HasColumnName("note").HasMaxLength(MevzuatParametresi.MetinMaxLength);
        b.Property(x => x.EkleyenKullaniciId).HasColumnName("created_by");
        b.Property(x => x.Zaman).HasColumnName("created_at");
        b.HasIndex(x => new { x.Anahtar, x.Baslangic }).IsUnique();
    }
}

internal sealed class TesvikTanimiConfiguration : IEntityTypeConfiguration<TesvikTanimiKaydi>
{
    public void Configure(EntityTypeBuilder<TesvikTanimiKaydi> b)
    {
        b.ToTable("incentive_definitions");
        b.HasKey(x => x.Kod);
        b.Property(x => x.Kod).HasColumnName("code").HasMaxLength(10);
        b.Property(x => x.Ad).HasColumnName("name").HasMaxLength(200).IsRequired();
        b.Property(x => x.YasalDayanak).HasColumnName("legal_basis").HasMaxLength(300).IsRequired();
        b.Property(x => x.KaynakUrl).HasColumnName("source_url").HasMaxLength(500);
        b.Property(x => x.Yontem).HasColumnName("method").HasMaxLength(40).IsRequired();
        b.Property(x => x.UygulamaBaslangic).HasColumnName("applies_from");
        b.Property(x => x.UygulamaBitis).HasColumnName("applies_to");
        b.Property(x => x.IseGirisBaslangic).HasColumnName("hire_from");
        b.Property(x => x.IseGirisBitis).HasColumnName("hire_to");
        b.Property(x => x.IlaveIstihdamGerekli).HasColumnName("requires_additional_employment");
        b.Property(x => x.IsyeriBazinda).HasColumnName("workplace_level");
        b.Property(x => x.Dogrulama).HasColumnName("verification").HasMaxLength(20).IsRequired();
        b.Property(x => x.BirlikteUygulanabilir).HasColumnName("combinable_with").HasMaxLength(200).IsRequired();
        b.Property(x => x.Notlar).HasColumnName("notes").HasMaxLength(1000);
        b.Property(x => x.Sira).HasColumnName("sort_order");
    }
}

internal sealed class PersonelConfiguration : IEntityTypeConfiguration<Personel>
{
    public void Configure(EntityTypeBuilder<Personel> b)
    {
        b.ToTable("employees");
        b.HasKey(x => x.Id);
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.TcIndeks).HasColumnName("national_id_index").HasMaxLength(Personel.IndeksLength).IsFixedLength().IsRequired();
        b.Property(x => x.TcKimlikNo).HasColumnName("national_id_enc").IsRequired();
        b.Property(x => x.TcSonHaneler).HasColumnName("national_id_last_digits").HasMaxLength(2).IsFixedLength().IsRequired();
        b.Property(x => x.AdSoyad).HasColumnName("full_name_enc");
        b.Property(x => x.DogumTarihi).HasColumnName("birth_date");
        b.Property(x => x.Cinsiyet).HasColumnName("gender").HasMaxLength(1).IsFixedLength();
        b.Property(x => x.IseGiris).HasColumnName("hire_date");
        b.Property(x => x.IstenCikis).HasColumnName("termination_date");
        b.Property(x => x.Engelli).HasColumnName("disabled");
        b.Property(x => x.OncekiAltiAyIssiz).HasColumnName("unemployed_prior_6_months");
        b.Property(x => x.IskurKayitli).HasColumnName("iskur_registered");
        b.Property(x => x.MeslekiBelge).HasColumnName("vocational_certificate").HasMaxLength(20);
        b.Property(x => x.SosyalYardimHanesi).HasColumnName("social_aid_household");
        b.Property(x => x.Kapsam2828).HasColumnName("law_2828_scope");
        b.Property(x => x.ArgePersoneli).HasColumnName("rnd_personnel");
        b.Property(x => x.OlusturmaZamani).HasColumnName("created_at");
        b.Property(x => x.GuncellemeZamani).HasColumnName("updated_at");
        b.HasOne<Workplace>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.IsyeriId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.IsyeriId, x.TcIndeks }).IsUnique();
    }
}

internal sealed class HizmetKaydiConfiguration : IEntityTypeConfiguration<HizmetKaydi>
{
    public void Configure(EntityTypeBuilder<HizmetKaydi> b)
    {
        b.ToTable("service_records");
        b.HasKey(x => x.Id);
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.PersonelId).HasColumnName("employee_id");
        b.Property(x => x.Donem).HasColumnName("period");
        b.Property(x => x.BelgeTuru).HasColumnName("document_type").HasMaxLength(5).IsRequired();
        b.Property(x => x.Kanun).HasColumnName("law_code").HasMaxLength(5).IsRequired();
        b.Property(x => x.PrimGunu).HasColumnName("premium_days");
        b.Property(x => x.Pek).HasColumnName("earnings").HasPrecision(18, 2);
        b.Property(x => x.EksikGunNedeni).HasColumnName("missing_day_reason").HasMaxLength(5);
        b.Property(x => x.Kaynak).HasColumnName("source").HasMaxLength(20).IsRequired();
        b.Property(x => x.Zaman).HasColumnName("updated_at");
        b.HasOne<Personel>().WithMany().HasForeignKey(x => x.PersonelId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Workplace>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.IsyeriId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.PersonelId, x.Donem, x.BelgeTuru, x.Kanun }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.IsyeriId, x.Donem });
    }
}

internal sealed class IsyeriTesvikProfiliConfiguration : IEntityTypeConfiguration<IsyeriTesvikProfili>
{
    public void Configure(EntityTypeBuilder<IsyeriTesvikProfili> b)
    {
        b.ToTable("workplace_incentive_profiles");
        b.HasKey(x => x.IsyeriId);
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.ImalatSektoru).HasColumnName("manufacturing");
        b.Property(x => x.Kamu).HasColumnName("public_sector");
        b.Property(x => x.IhaleIsi).HasColumnName("public_procurement");
        b.Property(x => x.BorcDurumu).HasColumnName("debt_status").HasMaxLength(30).IsRequired();
        b.Property(x => x.KayitDisiTespit).HasColumnName("unregistered_finding");
        b.Property(x => x.KisaVadeOrani).HasColumnName("short_term_rate").HasPrecision(8, 6);
        b.Property(x => x.IlkTescilTarihi).HasColumnName("first_registration_date");
        b.Property(x => x.TopluIsSozlesmesi).HasColumnName("collective_agreement");
        b.Property(x => x.LinyitTaskomuru).HasColumnName("coal_mining");
        b.Property(x => x.TehlikeSinifi).HasColumnName("hazard_class").HasMaxLength(20);
        b.Property(x => x.AgirIsKazasiSon3Yil).HasColumnName("severe_accident_last_3y");
        b.Property(x => x.IsgKatipSozlesmesi).HasColumnName("isg_katip_contract");
        b.Property(x => x.Ek4Baslangic).HasColumnName("ek4_start");
        b.Property(x => x.GuncellemeZamani).HasColumnName("updated_at");
        b.Property(x => x.Surum).IsRowVersion();
        b.HasOne<Workplace>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.IsyeriId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class TesvikAnaliziConfiguration : IEntityTypeConfiguration<TesvikAnalizi>
{
    public void Configure(EntityTypeBuilder<TesvikAnalizi> b)
    {
        b.ToTable("incentive_analyses");
        b.HasKey(x => x.Id);
        b.Property(x => x.Donem).HasColumnName("period");
        b.Property(x => x.BaslatanKullaniciId).HasColumnName("started_by");
        b.Property(x => x.Zaman).HasColumnName("created_at");
        b.Property(x => x.IsyeriSayisi).HasColumnName("workplace_count");
        b.Property(x => x.PersonelSayisi).HasColumnName("employee_count");
        b.Property(x => x.TesvikliPersonel).HasColumnName("incentivized_count");
        b.Property(x => x.UygunSayisi).HasColumnName("eligible_count");
        b.Property(x => x.KontrolBekleyen).HasColumnName("pending_count");
        b.Property(x => x.MevcutToplam).HasColumnName("current_total").HasPrecision(18, 2);
        b.Property(x => x.OnerilenToplam).HasColumnName("proposed_total").HasPrecision(18, 2);
        b.Property(x => x.KacirilanToplam).HasColumnName("missed_total").HasPrecision(18, 2);
        b.Property(x => x.BekleyenPotansiyel).HasColumnName("pending_potential").HasPrecision(18, 2);
        b.Property(x => x.IsyeriDestekToplami).HasColumnName("workplace_support_total").HasPrecision(18, 2);
        b.Property(x => x.SureMs).HasColumnName("duration_ms");
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.Zaman });
    }
}

internal sealed class TesvikAnalizSatiriConfiguration : IEntityTypeConfiguration<TesvikAnalizSatiri>
{
    public void Configure(EntityTypeBuilder<TesvikAnalizSatiri> b)
    {
        b.ToTable("incentive_analysis_rows");
        b.HasKey(x => x.Id);
        b.Property(x => x.AnalizId).HasColumnName("analysis_id");
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.PersonelId).HasColumnName("employee_id");
        b.Property(x => x.PrimGunu).HasColumnName("premium_days");
        b.Property(x => x.Pek).HasColumnName("earnings").HasPrecision(18, 2);
        b.Property(x => x.MevcutKanun).HasColumnName("current_law").HasMaxLength(10);
        b.Property(x => x.MevcutTutar).HasColumnName("current_amount").HasPrecision(18, 2);
        b.Property(x => x.OnerilenKanun).HasColumnName("proposed_law").HasMaxLength(10);
        b.Property(x => x.OnerilenTutar).HasColumnName("proposed_amount").HasPrecision(18, 2);
        b.Property(x => x.IlaveKazanc).HasColumnName("additional_gain").HasPrecision(18, 2);
        b.Property(x => x.Durum).HasColumnName("status").HasMaxLength(20).IsRequired();
        b.Property(x => x.Gerekce).HasColumnName("reason").HasMaxLength(TesvikAnalizSatiri.GerekceMaxLength).IsRequired();
        b.Property(x => x.KalanSureAy).HasColumnName("remaining_months");
        b.Property(x => x.Secenekler).HasColumnName("options").IsRequired();
        b.HasOne<TesvikAnalizi>().WithMany().HasForeignKey(x => x.AnalizId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Personel>().WithMany().HasForeignKey(x => x.PersonelId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.AnalizId, x.IsyeriId });
    }
}

internal sealed class TesvikAnalizIsyeriConfiguration : IEntityTypeConfiguration<TesvikAnalizIsyeri>
{
    public void Configure(EntityTypeBuilder<TesvikAnalizIsyeri> b)
    {
        b.ToTable("incentive_analysis_workplaces");
        b.HasKey(x => new { x.AnalizId, x.IsyeriId });
        b.Property(x => x.AnalizId).HasColumnName("analysis_id");
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.PersonelSayisi).HasColumnName("employee_count");
        b.Property(x => x.AltiAylikOrtalama).HasColumnName("six_month_average").HasPrecision(12, 2);
        b.Property(x => x.IlaveKontenjan).HasColumnName("additional_quota");
        b.Property(x => x.MevcutToplam).HasColumnName("current_total").HasPrecision(18, 2);
        b.Property(x => x.OnerilenToplam).HasColumnName("proposed_total").HasPrecision(18, 2);
        b.Property(x => x.KacirilanToplam).HasColumnName("missed_total").HasPrecision(18, 2);
        b.Property(x => x.DestekToplami).HasColumnName("support_total").HasPrecision(18, 2);
        b.Property(x => x.Destekler).HasColumnName("supports").IsRequired();
        b.HasOne<TesvikAnalizi>().WithMany().HasForeignKey(x => x.AnalizId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Workplace>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.IsyeriId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SgkBorcKaydiConfiguration : IEntityTypeConfiguration<SgkBorcKaydi>
{
    public void Configure(EntityTypeBuilder<SgkBorcKaydi> b)
    {
        b.ToTable("sgk_debts");
        b.HasKey(x => x.Id);
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.Tur).HasColumnName("kind").HasMaxLength(30).IsRequired();
        b.Property(x => x.Donem).HasColumnName("period");
        b.Property(x => x.Tutar).HasColumnName("amount").HasPrecision(18, 2);
        b.Property(x => x.Vade).HasColumnName("due_date");
        b.Property(x => x.Yapilandirildi).HasColumnName("restructured");
        b.Property(x => x.OdemeTarihi).HasColumnName("paid_date");
        b.Property(x => x.Aciklama).HasColumnName("note").HasMaxLength(SgkBorcKaydi.MetinMaxLength);
        b.Property(x => x.Kaynak).HasColumnName("source").HasMaxLength(10).IsRequired();
        b.Property(x => x.KullaniciId).HasColumnName("created_by");
        b.Property(x => x.OlusturmaZamani).HasColumnName("created_at");
        b.Property(x => x.GuncellemeZamani).HasColumnName("updated_at");
        b.Ignore(x => x.Acik);
        b.HasOne<Workplace>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.IsyeriId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.TenantId, x.IsyeriId, x.Vade });
    }
}

internal sealed class IsKazasiConfiguration : IEntityTypeConfiguration<IsKazasi>
{
    public void Configure(EntityTypeBuilder<IsKazasi> b)
    {
        b.ToTable("work_accidents");
        b.HasKey(x => x.Id);
        b.Property(x => x.IsyeriId).HasColumnName("workplace_id");
        b.Property(x => x.PersonelId).HasColumnName("employee_id");
        b.Property(x => x.KazaZamani).HasColumnName("occurred_at");
        b.Property(x => x.Sonuc).HasColumnName("outcome").HasMaxLength(30).IsRequired();
        b.Property(x => x.BildirimTarihi).HasColumnName("reported_date");
        b.Property(x => x.BildirimNo).HasColumnName("report_no").HasMaxLength(50);
        b.Property(x => x.Aciklama).HasColumnName("note").HasMaxLength(IsKazasi.MetinMaxLength);
        b.Property(x => x.KullaniciId).HasColumnName("created_by");
        b.Property(x => x.OlusturmaZamani).HasColumnName("created_at");
        b.Property(x => x.GuncellemeZamani).HasColumnName("updated_at");
        b.Ignore(x => x.Agir);
        b.HasOne<Workplace>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.IsyeriId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Personel>().WithMany().HasForeignKey(x => x.PersonelId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => new { x.TenantId, x.IsyeriId, x.KazaZamani });
    }
}
