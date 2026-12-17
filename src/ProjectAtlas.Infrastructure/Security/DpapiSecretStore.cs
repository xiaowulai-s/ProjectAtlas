using System.Security.Cryptography;
using System.Text;
using ProjectAtlas.Core.Abstractions;

namespace ProjectAtlas.Infrastructure.Security;

public sealed class DpapiSecretStore : ISecretStore
{
    private readonly string _directory;

    public DpapiSecretStore(string directory)
    {
        _directory = directory;
        Directory.CreateDirectory(_directory);
    }

    public string? Get(string key)
    {
        var path = GetPath(key);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            if (!OperatingSystem.IsWindows())
            {
                return null;
            }

            var encrypted = File.ReadAllBytes(path);
            var decrypted = ProtectedData.Unprotect(
                encrypted,
                optionalEntropy: null,
                DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(decrypted);
        }
        catch
        {
            return null;
        }
    }

    public void Save(string key, string value)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("DPAPI requires Windows.");
        }

        Directory.CreateDirectory(_directory);
        var encrypted = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(value),
            optionalEntropy: null,
            DataProtectionScope.CurrentUser);
        File.WriteAllBytes(GetPath(key), encrypted);
    }

    public void Delete(string key)
    {
        var path = GetPath(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private string GetPath(string key)
    {
        var safeKey = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(_directory, safeKey + ".bin");
    }
}
