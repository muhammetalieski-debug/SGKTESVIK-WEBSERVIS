using Doruk.Application.Denetim;
using Doruk.Application.Ortak;
using Doruk.Domain.Kullanicilar;
using Doruk.Domain.Ortak;
using Doruk.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Infrastructure.Kimlik;

public sealed record KullaniciDto(
    Guid Id,
    string Eposta,
    string AdSoyad,
    Guid? KiraciId,
    IReadOnlyList<string> Roller,
    bool Aktif,
    bool Kilitli,
    bool TotpEtkin,
    DateTimeOffset? SonGirisZamani);

public sealed record KullaniciOlustur(string Eposta, string AdSoyad, IReadOnlyList<string> Roller, string GeciciParola, Guid? KiraciId);

/// <summary>Kullanıcı güncelleme. <c>Eposta</c> boş bırakılırsa değişmez; değişirse giriş adı da değişir.</summary>
public sealed record KullaniciGuncelle(string AdSoyad, IReadOnlyList<string> Roller, bool Aktif, string? Eposta = null);

/// <summary>Yöneticinin belirlediği yeni geçici parola. Kullanıcı ilk girişte parolasını değiştirmek zorundadır.</summary>
public sealed record ParolaSifirla(string GeciciParola);

public sealed record IsyeriYetkisiDto(Guid IsyeriId, bool Sorgu, bool Yazma, bool Onay);

/// <summary>
/// Kullanıcı yönetimi. Kiracı yöneticisi yalnızca kendi kiracısındaki kullanıcıları yönetir (uygulama kontrolü + RLS);
/// süper yönetici kiracı oluşturduktan sonra o kiracının ilk yöneticisini açar.
/// </summary>
public sealed class KullaniciYonetimService(
    UserManager<Kullanici> users,
    DorukDbContext db,
    ITenantContext tenant,
    DenetimKaydedici denetim)
{
    public async Task<Sayfa<KullaniciDto>> ListeleAsync(SayfaIstegi istek, Guid? kiraciId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(istek);
        var sorgu = Kapsam(kiraciId);
        var toplam = await sorgu.CountAsync(ct).ConfigureAwait(false);
        var liste = await sorgu.OrderBy(u => u.AdSoyad).Skip(istek.Atla).Take(istek.GecerliBoyut).ToListAsync(ct).ConfigureAwait(false);
        var dtolar = new List<KullaniciDto>(liste.Count);
        foreach (var u in liste)
        {
            dtolar.Add(await Dto(u).ConfigureAwait(false));
        }

        return new Sayfa<KullaniciDto>(dtolar, toplam, istek.GecerliSayfa, istek.GecerliBoyut);
    }

    public async Task<KullaniciDto> GetirAsync(Guid id, CancellationToken ct) => await Dto(await Bul(id, ct).ConfigureAwait(false)).ConfigureAwait(false);

    public async Task<KullaniciDto> OlusturAsync(KullaniciOlustur komut, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(komut);
        var hedefKiraci = tenant.SuperYonetici ? komut.KiraciId : tenant.GerekliTenantId;
        if (!tenant.SuperYonetici && komut.KiraciId is { } k && k != hedefKiraci)
        {
            throw new ForbiddenException("Başka bir kiracıya kullanıcı eklenemez.");
        }

        RolleriDogrula(komut.Roller, hedefKiraci);
        if (hedefKiraci is { } kid && !await db.Tenants.AnyAsync(t => t.Id == kid, ct).ConfigureAwait(false))
        {
            throw new NotFoundException("Kiracı bulunamadı.");
        }

        var u = new Kullanici
        {
            UserName = Zorunlu(komut.Eposta, "E-posta"),
            Email = Zorunlu(komut.Eposta, "E-posta"),
            AdSoyad = Zorunlu(komut.AdSoyad, "Ad soyad"),
            TenantId = hedefKiraci,
            ParolaDegistirmeli = true,
            LockoutEnabled = true,
        };

        Kontrol(await users.CreateAsync(u, komut.GeciciParola).ConfigureAwait(false));
        Kontrol(await users.AddToRolesAsync(u, komut.Roller.Distinct()).ConfigureAwait(false));
        await Denetle("kullanici.olustur", u, new { roller = komut.Roller.Distinct().Order(StringComparer.Ordinal).ToArray() }, ct).ConfigureAwait(false);
        return await Dto(u).ConfigureAwait(false);
    }

    public async Task<KullaniciDto> GuncelleAsync(Guid id, KullaniciGuncelle komut, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(komut);
        var u = await Bul(id, ct).ConfigureAwait(false);
        RolleriDogrula(komut.Roller, u.TenantId);

        if (u.Id == tenant.KullaniciId && (!komut.Aktif || !AyniRoller(await users.GetRolesAsync(u).ConfigureAwait(false), komut.Roller)))
        {
            throw new DomainException("Kendi hesabınızı pasifleştiremez veya rollerinizi değiştiremezsiniz.");
        }

        u.AdSoyad = Zorunlu(komut.AdSoyad, "Ad soyad");
        var epostaDegisti = false;
        if (!string.IsNullOrWhiteSpace(komut.Eposta))
        {
            var yeni = komut.Eposta.Trim();
            if (!string.Equals(yeni, u.Email, StringComparison.OrdinalIgnoreCase))
            {
                if (u.Id == tenant.KullaniciId)
                {
                    throw new DomainException("Kendi e-posta adresinizi buradan değiştiremezsiniz.");
                }

                // Identity e-posta ve kullanıcı adı benzersizliğini denetler.
                Kontrol(await users.SetEmailAsync(u, yeni).ConfigureAwait(false));
                Kontrol(await users.SetUserNameAsync(u, yeni).ConfigureAwait(false));
                epostaDegisti = true;
            }
            else if (!string.Equals(yeni, u.Email, StringComparison.Ordinal))
            {
                u.Email = yeni;
                u.UserName = yeni;
            }
        }

        var pasiflesti = u.Aktif && !komut.Aktif;
        u.Aktif = komut.Aktif;
        if (pasiflesti)
        {
            // Açık oturumlar en geç güvenlik damgası doğrulama aralığında kapanır.
            u.LockoutEnd = DateTimeOffset.MaxValue;
        }
        else if (komut.Aktif && u.LockoutEnd == DateTimeOffset.MaxValue)
        {
            u.LockoutEnd = null;
        }

        Kontrol(await users.UpdateAsync(u).ConfigureAwait(false));

        var mevcut = await users.GetRolesAsync(u).ConfigureAwait(false);
        var eklenecek = komut.Roller.Distinct().Except(mevcut).ToList();
        var silinecek = mevcut.Except(komut.Roller).ToList();
        if (eklenecek.Count > 0)
        {
            Kontrol(await users.AddToRolesAsync(u, eklenecek).ConfigureAwait(false));
        }

        if (silinecek.Count > 0)
        {
            Kontrol(await users.RemoveFromRolesAsync(u, silinecek).ConfigureAwait(false));
        }

        if (pasiflesti || epostaDegisti || eklenecek.Count > 0 || silinecek.Count > 0)
        {
            Kontrol(await users.UpdateSecurityStampAsync(u).ConfigureAwait(false));
        }

        // E-posta kişisel veridir: denetime yalnızca değiştiği bilgisi yazılır.
        await Denetle("kullanici.guncelle", u, new { aktif = u.Aktif, epostaDegisti, eklenenRoller = eklenecek, kaldirilanRoller = silinecek }, ct).ConfigureAwait(false);

        return await Dto(u).ConfigureAwait(false);
    }

    public async Task KilidiAcAsync(Guid id, CancellationToken ct)
    {
        var u = await Bul(id, ct).ConfigureAwait(false);
        if (!u.Aktif)
        {
            throw new DomainException("Pasif kullanıcının kilidi açılamaz; önce kullanıcıyı etkinleştirin.");
        }

        Kontrol(await users.SetLockoutEndDateAsync(u, null).ConfigureAwait(false));
        Kontrol(await users.ResetAccessFailedCountAsync(u).ConfigureAwait(false));
        await Denetle("kullanici.kilit_ac", u, null, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Yönetici, kullanıcıya yeni geçici parola verir: kilit açılır, açık oturumlar düşer ve kullanıcı ilk girişte
    /// parolasını değiştirmek zorunda kalır. Kendi parolası için parola değiştirme ekranı kullanılır.
    /// </summary>
    public async Task ParolaSifirlaAsync(Guid id, ParolaSifirla komut, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(komut);
        var u = await Bul(id, ct).ConfigureAwait(false);
        if (u.Id == tenant.KullaniciId)
        {
            throw new DomainException("Kendi parolanızı buradan sıfırlayamazsınız; parola değiştirme ekranını kullanın.");
        }

        if (string.IsNullOrEmpty(komut.GeciciParola))
        {
            throw new DomainException("Geçici parola boş olamaz.");
        }

        var belirtec = await users.GeneratePasswordResetTokenAsync(u).ConfigureAwait(false);
        Kontrol(await users.ResetPasswordAsync(u, belirtec, komut.GeciciParola).ConfigureAwait(false));
        u.ParolaDegistirmeli = true;
        if (u.Aktif)
        {
            u.LockoutEnd = null;
        }

        u.AccessFailedCount = 0;
        Kontrol(await users.UpdateAsync(u).ConfigureAwait(false));
        Kontrol(await users.UpdateSecurityStampAsync(u).ConfigureAwait(false));
        await Denetle("kullanici.parola_sifirla", u, null, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// İki aşamalı doğrulamayı kapatır ve anahtarı geçersiz kılar (telefon kaybı vb.). Firma veya süper yönetici
    /// için TOTP zorunluysa kullanıcı bir sonraki girişte yeniden kurmak zorundadır.
    /// </summary>
    public async Task IkiAsamaliSifirlaAsync(Guid id, CancellationToken ct)
    {
        var u = await Bul(id, ct).ConfigureAwait(false);
        if (u.Id == tenant.KullaniciId)
        {
            throw new DomainException("Kendi iki aşamalı doğrulamanızı sıfırlayamazsınız; başka bir yöneticiden isteyin.");
        }

        Kontrol(await users.SetTwoFactorEnabledAsync(u, false).ConfigureAwait(false));
        Kontrol(await users.ResetAuthenticatorKeyAsync(u).ConfigureAwait(false));
        Kontrol(await users.UpdateSecurityStampAsync(u).ConfigureAwait(false));
        await Denetle("kullanici.iki_asamali_sifirla", u, null, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<IsyeriYetkisiDto>> YetkileriGetirAsync(Guid id, CancellationToken ct)
    {
        _ = await Bul(id, ct).ConfigureAwait(false);
        return await db.IsyeriYetkileri.Where(y => y.KullaniciId == id)
            .OrderBy(y => y.IsyeriId)
            .Select(y => new IsyeriYetkisiDto(y.IsyeriId, y.Sorgu, y.Yazma, y.Onay))
            .ToListAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Kullanıcının işyeri yetkilerini verilen listeyle değiştirir.</summary>
    public async Task<IReadOnlyList<IsyeriYetkisiDto>> YetkileriAyarlaAsync(Guid id, IReadOnlyList<IsyeriYetkisiDto> yetkiler, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(yetkiler);
        var tenantId = tenant.GerekliTenantId;
        var u = await Bul(id, ct).ConfigureAwait(false);
        if (u.TenantId != tenantId)
        {
            throw new NotFoundException("Kullanıcı bulunamadı.");
        }

        var roller = await users.GetRolesAsync(u).ConfigureAwait(false);
        var isyeriIdleri = yetkiler.Select(y => y.IsyeriId).Distinct().ToList();
        if (isyeriIdleri.Count != yetkiler.Count)
        {
            throw new DomainException("Aynı işyeri listede birden fazla kez geçiyor.");
        }

        var mevcutIsyerleri = await db.Workplaces.Where(w => isyeriIdleri.Contains(w.Id)).CountAsync(ct).ConfigureAwait(false);
        if (mevcutIsyerleri != isyeriIdleri.Count)
        {
            throw new NotFoundException("Listedeki işyerlerinden biri bulunamadı.");
        }

        foreach (var y in yetkiler)
        {
            if (y.Yazma && !roller.Any(r => r is Roller.Uzman or Roller.Onaylayici))
            {
                throw new DomainException("YAZMA yetkisi yalnızca Uzman veya Onaylayıcı rolündeki kullanıcıya verilebilir.");
            }

            if (y.Onay && !roller.Contains(Roller.Onaylayici))
            {
                throw new DomainException("ONAY yetkisi yalnızca Onaylayıcı rolündeki kullanıcıya verilebilir.");
            }
        }

        var eski = await db.IsyeriYetkileri.Where(y => y.KullaniciId == id).ToListAsync(ct).ConfigureAwait(false);
        db.IsyeriYetkileri.RemoveRange(eski);
        foreach (var y in yetkiler)
        {
            var izin = IsyeriIzni.Sorgu | (y.Yazma ? IsyeriIzni.Yazma : 0) | (y.Onay ? IsyeriIzni.Onay : 0);
            db.IsyeriYetkileri.Add(new IsyeriYetkisi(tenantId, id, y.IsyeriId, izin));
        }

        denetim.Ekle(new DenetimOlayi("kullanici.isyeri_yetkileri", "kullanici", id.ToString())
        {
            KiraciId = tenantId,
            Ayrinti = new { yetkiler = yetkiler.Select(y => new { isyeriId = y.IsyeriId, sorgu = true, yazma = y.Yazma, onay = y.Onay }).ToArray() },
        });

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return await YetkileriGetirAsync(id, ct).ConfigureAwait(false);
    }

    /// <summary>Kullanıcı işlemini hedef kullanıcının firmasının zincirine yazar (süper yöneticinin işlemleri dahil).</summary>
    private Task Denetle(string islem, Kullanici hedef, object? ayrinti, CancellationToken ct) =>
        denetim.KaydetAsync(new DenetimOlayi(islem, "kullanici", hedef.Id.ToString()) { KiraciId = hedef.TenantId, Ayrinti = ayrinti }, ct);

    private IQueryable<Kullanici> Kapsam(Guid? kiraciId)
    {
        if (tenant.SuperYonetici)
        {
            return kiraciId is { } k ? db.Users.Where(u => u.TenantId == k) : db.Users;
        }

        var t = tenant.GerekliTenantId;
        return db.Users.Where(u => u.TenantId == t);
    }

    private async Task<Kullanici> Bul(Guid id, CancellationToken ct) =>
        await Kapsam(null).FirstOrDefaultAsync(u => u.Id == id, ct).ConfigureAwait(false)
        ?? throw new NotFoundException("Kullanıcı bulunamadı.");

    private void RolleriDogrula(IReadOnlyList<string> roller, Guid? hedefKiraci)
    {
        if (roller is null || roller.Count == 0)
        {
            throw new DomainException("En az bir rol seçilmelidir.");
        }

        var gecerli = hedefKiraci is null ? [Roller.SuperYonetici] : Roller.KiraciRolleri;
        var gecersiz = roller.Where(r => !gecerli.Contains(r)).ToList();
        if (gecersiz.Count > 0)
        {
            throw new DomainException(hedefKiraci is null
                ? "Kiracıya bağlı olmayan kullanıcı yalnızca Süper Yönetici olabilir."
                : $"Geçersiz rol: {string.Join(", ", gecersiz)}. Kiracı kullanıcıları: {string.Join(", ", Roller.KiraciRolleri)}.");
        }

        if (hedefKiraci is null && !tenant.SuperYonetici)
        {
            throw new ForbiddenException("Süper yönetici yalnızca süper yönetici tarafından oluşturulabilir.");
        }
    }

    private async Task<KullaniciDto> Dto(Kullanici u) => new(
        u.Id,
        u.Email ?? string.Empty,
        u.AdSoyad,
        u.TenantId,
        [.. (await users.GetRolesAsync(u).ConfigureAwait(false)).Order(StringComparer.Ordinal)],
        u.Aktif,
        u.LockoutEnd > DateTimeOffset.UtcNow,
        u.TwoFactorEnabled,
        u.SonGirisZamani);

    private static bool AyniRoller(IEnumerable<string> a, IEnumerable<string> b) => a.ToHashSet().SetEquals(b);

    private static string Zorunlu(string? deger, string alan) =>
        string.IsNullOrWhiteSpace(deger) ? throw new DomainException($"{alan} boş olamaz.") : deger.Trim();

    /// <summary>Identity hatalarını Türkçe alan kuralı hatasına çevirir (bkz. <see cref="TurkceIdentityHatalari"/>).</summary>
    internal static void Kontrol(IdentityResult sonuc)
    {
        if (!sonuc.Succeeded)
        {
            throw new DomainException(string.Join(" ", sonuc.Errors.Select(e => e.Description)));
        }
    }
}
