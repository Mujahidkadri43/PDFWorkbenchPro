using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace PDFWorkbench.Security;

[SupportedOSPlatform("windows")]
public static class DpapiSecretProtector
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("PDFWorkbenchPro.LocalProtection.v1");

    public static string Protect(string plainText)
    {
        var bytes = Encoding.UTF8.GetBytes(plainText);
        var protectedBytes = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(protectedBytes);
    }

    public static string Unprotect(string protectedBase64)
    {
        var protectedBytes = Convert.FromBase64String(protectedBase64);
        var bytes = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(bytes);
    }
}
