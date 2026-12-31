using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Xunit;
using Zer0Talk.Services;
using Zer0Talk.Utilities;

namespace Zer0Talk.Tests;

public class BackupArchiveServiceTests
{
    [Fact]
    public void CreatePreRestoreSafetyBackup_WritesDecryptableArchiveOfCurrentData()
    {
        var root = Path.Combine(Path.GetTempPath(), "Zer0Talk-backup-test-" + Guid.NewGuid().ToString("N"));
        var passphrase = "backup-safety-test";
        Directory.CreateDirectory(root);

        try
        {
            File.WriteAllText(Path.Combine(root, "contacts.p2e"), "encrypted contacts fixture");

            var backupPath = BackupArchiveService.CreatePreRestoreSafetyBackup(root, passphrase, "test-version");

            Assert.True(File.Exists(backupPath));
            Assert.StartsWith(Path.Combine(root, "backups", "full"), backupPath, StringComparison.OrdinalIgnoreCase);

            var encrypted = File.ReadAllBytes(backupPath);
            var zipBytes = new EncryptionService().Decrypt(encrypted, passphrase);
            using var stream = new MemoryStream(zipBytes);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            Assert.NotNull(archive.GetEntry(BackupArchiveFormat.ManifestEntryName));

            using var contactsReader = new StreamReader(archive.GetEntry("contacts.p2e")!.Open(), Encoding.UTF8);
            Assert.Equal("encrypted contacts fixture", contactsReader.ReadToEnd());
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
