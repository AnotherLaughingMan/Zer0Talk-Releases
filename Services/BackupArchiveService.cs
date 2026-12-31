using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using Zer0Talk.Containers;
using Zer0Talk.Utilities;

namespace Zer0Talk.Services;

public static class BackupArchiveService
{
    public static byte[] CreateBackupZipBytes(string root, string appVersion)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var fileName in BackupArchiveFormat.IncludeFiles)
            {
                var fullPath = Path.Combine(root, fileName);
                if (File.Exists(fullPath)) archive.CreateEntryFromFile(fullPath, fileName, CompressionLevel.Optimal);
            }

            foreach (var directoryName in BackupArchiveFormat.IncludeRoots)
            {
                var fullDirectory = Path.Combine(root, directoryName);
                if (!Directory.Exists(fullDirectory)) continue;

                foreach (var filePath in Directory.GetFiles(fullDirectory, "*", SearchOption.AllDirectories))
                {
                    var relativePath = Path.GetRelativePath(root, filePath).Replace('\\', '/');
                    archive.CreateEntryFromFile(filePath, relativePath, CompressionLevel.Optimal);
                }
            }

            BackupArchiveFormat.WriteManifest(archive, appVersion);
        }

        return stream.ToArray();
    }

    public static string CreatePreRestoreSafetyBackup(string root, string passphrase, string appVersion)
    {
        byte[]? zipBytes = null;
        byte[]? encryptedBytes = null;
        string? temporaryPath = null;

        try
        {
            zipBytes = CreateBackupZipBytes(root, appVersion);
            encryptedBytes = new EncryptionService().Encrypt(zipBytes, passphrase);

            var backupDirectory = Path.Combine(root, "backups", "full");
            Directory.CreateDirectory(backupDirectory);
            var backupPath = Path.Combine(
                backupDirectory,
                $"pre-restore-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.ztbackup");
            temporaryPath = Path.Combine(backupDirectory, $".{Guid.NewGuid():N}.tmp");

            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, FileOptions.WriteThrough))
            {
                stream.Write(encryptedBytes, 0, encryptedBytes.Length);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, backupPath, overwrite: false);
            return backupPath;
        }
        finally
        {
            if (zipBytes is not null) CryptographicOperations.ZeroMemory(zipBytes);
            if (encryptedBytes is not null) CryptographicOperations.ZeroMemory(encryptedBytes);
            if (temporaryPath is not null && File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }
}
