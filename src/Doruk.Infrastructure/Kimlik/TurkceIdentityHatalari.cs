using System.Globalization;
using Microsoft.AspNetCore.Identity;

namespace Doruk.Infrastructure.Kimlik;

/// <summary>ASP.NET Core Identity hata mesajlarının Türkçesi.</summary>
public sealed class TurkceIdentityHatalari : IdentityErrorDescriber
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public override IdentityError DefaultError() => Hata(nameof(DefaultError), "Bilinmeyen bir hata oluştu.");
    public override IdentityError ConcurrencyFailure() => Hata(nameof(ConcurrencyFailure), "Kayıt başka biri tarafından değiştirilmiş. Tekrar deneyin.");
    public override IdentityError PasswordMismatch() => Hata(nameof(PasswordMismatch), "Parola hatalı.");
    public override IdentityError InvalidToken() => Hata(nameof(InvalidToken), "Doğrulama kodu geçersiz.");
    public override IdentityError InvalidUserName(string? userName) => Hata(nameof(InvalidUserName), "Kullanıcı adı geçersiz.");
    public override IdentityError InvalidEmail(string? email) => Hata(nameof(InvalidEmail), "E-posta adresi geçersiz.");
    public override IdentityError DuplicateUserName(string userName) => Hata(nameof(DuplicateUserName), "Bu e-posta adresiyle kayıtlı bir kullanıcı zaten var.");
    public override IdentityError DuplicateEmail(string email) => Hata(nameof(DuplicateEmail), "Bu e-posta adresiyle kayıtlı bir kullanıcı zaten var.");
    public override IdentityError UserAlreadyInRole(string role) => Hata(nameof(UserAlreadyInRole), $"Kullanıcı zaten {role} rolünde.");
    public override IdentityError UserNotInRole(string role) => Hata(nameof(UserNotInRole), $"Kullanıcı {role} rolünde değil.");
    public override IdentityError UserLockoutNotEnabled() => Hata(nameof(UserLockoutNotEnabled), "Bu kullanıcı için kilitleme kapalı.");
    public override IdentityError PasswordTooShort(int length) => Hata(nameof(PasswordTooShort), string.Format(Tr, "Parola en az {0} karakter olmalıdır.", length));
    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) => Hata(nameof(PasswordRequiresUniqueChars), string.Format(Tr, "Parola en az {0} farklı karakter içermelidir.", uniqueChars));
    public override IdentityError PasswordRequiresNonAlphanumeric() => Hata(nameof(PasswordRequiresNonAlphanumeric), "Parola en az bir özel karakter içermelidir.");
    public override IdentityError PasswordRequiresDigit() => Hata(nameof(PasswordRequiresDigit), "Parola en az bir rakam içermelidir.");
    public override IdentityError PasswordRequiresLower() => Hata(nameof(PasswordRequiresLower), "Parola en az bir küçük harf içermelidir.");
    public override IdentityError PasswordRequiresUpper() => Hata(nameof(PasswordRequiresUpper), "Parola en az bir büyük harf içermelidir.");
    public override IdentityError RecoveryCodeRedemptionFailed() => Hata(nameof(RecoveryCodeRedemptionFailed), "Kurtarma kodu geçersiz.");

    private static IdentityError Hata(string kod, string aciklama) => new() { Code = kod, Description = aciklama };
}
