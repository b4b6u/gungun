using System.Text;
using Gungun.Interop;
using Gungun.Services;

namespace Gungun.Services.Backup;

/// <summary>
/// The passphrase for automatic shared-folder sync, sealed with the signed-in user's DPAPI key and
/// kept beside the database. It exists only while the user opts in; clearing it turns auto-sync off
/// in practice, since startup has nothing to unseal.
/// </summary>
internal static class SyncPassphraseStore
{
    private static string Path => AppData.File("sync.key");

    internal static bool HasPassphrase => File.Exists(Path);

    internal static bool Save(string passphrase)
    {
        if (string.IsNullOrWhiteSpace(passphrase))
        {
            return false;
        }

        var sealedBytes = DataProtection.Protect(Encoding.UTF8.GetBytes(passphrase), "Gungun sync passphrase");
        if (sealedBytes is null)
        {
            return false;
        }

        try
        {
            AtomicFile.WriteAllBytes(Path, sealedBytes);
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Log("Could not save the remembered sync passphrase", ex);
            return false;
        }
    }

    internal static string? Load()
    {
        if (!File.Exists(Path))
        {
            return null;
        }

        var plain = DataProtection.Unprotect(File.ReadAllBytes(Path));
        return plain is null ? null : Encoding.UTF8.GetString(plain);
    }

    internal static void Clear()
    {
        try
        {
            if (File.Exists(Path))
            {
                File.Delete(Path);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("Could not remove the remembered sync passphrase", ex);
        }
    }
}
