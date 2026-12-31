using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Zer0Talk.Utilities;

namespace Zer0Talk.Services;

public sealed record ProfilePassphraseBackupResult(bool Succeeded, string Path, string? Error);

public static class ProfilePassphraseBackupService
{
    public static string GetBackupPath(string? profileSuffix, string documentsRoot)
    {
        var profileName = UserProfileManager.GetProfileName(profileSuffix);
        if (!UserProfileManager.TryNormalizeProfileName(profileName, out var normalizedName, out _, out var error))
        {
            throw new ArgumentException(error, nameof(profileSuffix));
        }
        profileName = normalizedName;

        return Path.Combine(
            documentsRoot,
            "Zer0Talk",
            "Profiles",
            profileName,
            $"passphrase-{profileName}.txt");
    }

    public static ProfilePassphraseBackupResult SaveForCurrentProfile(string passphrase)
    {
        var documentsRoot = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(documentsRoot))
        {
            return new ProfilePassphraseBackupResult(false, string.Empty, "The Documents folder is unavailable.");
        }

        return SaveForProfile(passphrase, AppDataPaths.ProfileSuffix, documentsRoot, AppDataPaths.GetAppDataRoot());
    }

    public static ProfilePassphraseBackupResult SaveForProfile(
        string passphrase,
        string? profileSuffix,
        string documentsRoot,
        string appDataRoot)
    {
        if (string.IsNullOrEmpty(passphrase))
        {
            return new ProfilePassphraseBackupResult(false, string.Empty, "There is no unlocked passphrase to back up.");
        }

        if (string.IsNullOrWhiteSpace(documentsRoot))
        {
            return new ProfilePassphraseBackupResult(false, string.Empty, "The Documents folder is unavailable.");
        }

        var targetPath = GetBackupPath(profileSuffix, documentsRoot);
        var targetDirectory = Path.GetDirectoryName(targetPath)!;
        var legacyPaths = GetLegacyPaths(profileSuffix, documentsRoot, appDataRoot);
        var tempPath = Path.Combine(targetDirectory, $".passphrase-{Guid.NewGuid():N}.tmp");
        var plaintext = Encoding.UTF8.GetBytes(passphrase);

        try
        {
            Directory.CreateDirectory(targetDirectory);

            if (!File.Exists(targetPath))
            {
                foreach (var legacyPath in legacyPaths)
                {
                    if (!File.Exists(legacyPath)) continue;
                    File.Move(legacyPath, targetPath, overwrite: false);
                    break;
                }
            }

            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(plaintext, 0, plaintext.Length);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, targetPath, overwrite: true);

            foreach (var legacyPath in legacyPaths)
            {
                if (File.Exists(legacyPath)) File.Delete(legacyPath);
            }

            return new ProfilePassphraseBackupResult(true, targetPath, null);
        }
        catch (Exception ex)
        {
            return new ProfilePassphraseBackupResult(false, targetPath, ex.Message);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    private static IReadOnlyList<string> GetLegacyPaths(string? profileSuffix, string documentsRoot, string appDataRoot)
    {
        var profileDirectory = UserProfileManager.GetProfileDirectory(profileSuffix, appDataRoot);
        var paths = new List<string> { Path.Combine(profileDirectory, "passphrase.txt") };

        if (string.IsNullOrWhiteSpace(profileSuffix))
        {
            paths.Add(Path.Combine(documentsRoot, "Zer0Talk", "passphrase.txt"));
        }

        return paths;
    }
}
