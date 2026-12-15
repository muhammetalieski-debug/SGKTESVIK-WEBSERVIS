namespace Doruk.UnitTests.Kasa;

/// <summary>Yalnızca Windows'ta çalışır (DPAPI). CI'da Windows işinde koşar.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "DPAPI yalnızca Windows'ta test edilebilir.";
        }
    }
}

/// <summary>
/// <c>DORUK_TEST_VAULT_ADDR</c> ve <c>DORUK_TEST_VAULT_TOKEN</c> tanımlıysa çalışır (CI'da Vault servisiyle).
/// </summary>
public sealed class VaultFactAttribute : FactAttribute
{
    public VaultFactAttribute()
    {
        if (string.IsNullOrEmpty(VaultOrtami.Adres) || string.IsNullOrEmpty(VaultOrtami.Token))
        {
            Skip = "DORUK_TEST_VAULT_ADDR / DORUK_TEST_VAULT_TOKEN tanımlı değil.";
        }
    }
}

internal static class VaultOrtami
{
    public static string? Adres => Environment.GetEnvironmentVariable("DORUK_TEST_VAULT_ADDR");

    public static string? Token => Environment.GetEnvironmentVariable("DORUK_TEST_VAULT_TOKEN");
}
