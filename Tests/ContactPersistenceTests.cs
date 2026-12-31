using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Xunit;
using Zer0Talk.Containers;
using Zer0Talk.Models;
using Zer0Talk.Services;
using Zer0Talk.Utilities;

namespace Zer0Talk.Tests;

public class ContactPersistenceTests
{
    [Fact]
    public void Load_RestoresLatestReadableBackup_WhenPrimaryFileIsEmpty()
    {
        var suffix = "tests-contacts-" + Guid.NewGuid().ToString("N");
        AppDataPaths.SetProfileSuffix(suffix);

        try
        {
            var root = AppDataPaths.Root;
            var backupDirectory = Path.Combine(root, "backups", "contacts");
            var backupPath = Path.Combine(backupDirectory, "contacts-20261231-120000.p2e");
            var contactsPath = Path.Combine(root, "contacts.p2e");
            var passphrase = "contact-recovery-test";
            var expected = new Contact { UID = "backup-contact", DisplayName = "Recovered Contact" };
            var payload = JsonSerializer.SerializeToUtf8Bytes(new List<Contact> { expected }, SerializationDefaults.Indented);

            var container = new P2EContainer();
            container.SaveFile(backupPath, payload, passphrase);
            Directory.CreateDirectory(root);
            File.WriteAllBytes(contactsPath, Array.Empty<byte>());

            var manager = new ContactManager();
            manager.Load(passphrase);

            var recovered = Assert.Single(manager.Contacts);
            Assert.Equal(expected.UID, recovered.UID);
            Assert.Equal(expected.DisplayName, recovered.DisplayName);

            var restoredPayload = container.LoadFile(contactsPath, passphrase);
            var restoredContacts = JsonSerializer.Deserialize<List<Contact>>(restoredPayload);
            Assert.NotNull(restoredContacts);
            Assert.Single(restoredContacts);
            Assert.Equal(expected.UID, restoredContacts[0].UID);
        }
        finally
        {
            var root = AppDataPaths.Root;
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            AppDataPaths.SetProfileSuffix(null);
        }
    }

    [Fact]
    public void Save_DoesNotOverwriteContactsAfterLoadFailure()
    {
        var suffix = "tests-contacts-" + Guid.NewGuid().ToString("N");
        AppDataPaths.SetProfileSuffix(suffix);

        try
        {
            var root = AppDataPaths.Root;
            Directory.CreateDirectory(root);
            var contactsPath = Path.Combine(root, "contacts.p2e");
            var damagedContents = new byte[] { 1, 2, 3 };
            File.WriteAllBytes(contactsPath, damagedContents);

            var manager = new ContactManager();
            manager.Load("contact-recovery-test");
            manager.Save("contact-recovery-test");

            Assert.Equal(damagedContents, File.ReadAllBytes(contactsPath));
        }
        finally
        {
            var root = AppDataPaths.Root;
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            AppDataPaths.SetProfileSuffix(null);
        }
    }

    [Fact]
    public void CreateBackup_VerifiesEncryptedSnapshot()
    {
        var suffix = "tests-contacts-backup-" + Guid.NewGuid().ToString("N");
        AppDataPaths.SetProfileSuffix(suffix);

        try
        {
            var root = AppDataPaths.Root;
            var contactsPath = Path.Combine(root, "contacts.p2e");
            var passphrase = "contact-backup-test";
            var container = new P2EContainer();
            container.SaveFile(contactsPath, JsonSerializer.SerializeToUtf8Bytes(new List<Contact>()), passphrase);

            var manager = new ContactManager();
            manager.Load(passphrase);
            Assert.True(manager.AddContact(new Contact { UID = "backup-contact", DisplayName = "Backup Contact" }, passphrase));
            Assert.True(manager.FlushPendingSaves());

            var backup = manager.CreateBackup(passphrase);
            var verification = manager.VerifyBackups(passphrase);

            Assert.True(backup.Succeeded, backup.Error);
            Assert.True(File.Exists(backup.BackupPath));
            Assert.Equal(1, backup.ContactCount);
            Assert.True(verification.TotalFiles > 0);
            Assert.Equal(verification.TotalFiles, verification.VerifiedFiles);
            Assert.Equal(0, verification.UnreadableFiles);
        }
        finally
        {
            var root = AppDataPaths.Root;
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            AppDataPaths.SetProfileSuffix(null);
        }
    }

    [Fact]
    public void RestoreLatestVerifiedBackup_CreatesSafetyBackupAndRestoresContacts()
    {
        var suffix = "tests-contacts-restore-" + Guid.NewGuid().ToString("N");
        AppDataPaths.SetProfileSuffix(suffix);

        try
        {
            var root = AppDataPaths.Root;
            var contactsPath = Path.Combine(root, "contacts.p2e");
            var passphrase = "contact-restore-test";
            var container = new P2EContainer();
            container.SaveFile(contactsPath, JsonSerializer.SerializeToUtf8Bytes(new List<Contact>()), passphrase);

            var manager = new ContactManager();
            manager.Load(passphrase);
            Assert.True(manager.AddContact(new Contact { UID = "restore-contact", DisplayName = "Restore Contact" }, passphrase));
            manager.Save(passphrase);
            Assert.True(manager.FlushPendingSaves());
            var expectedBackup = manager.CreateBackup(passphrase);
            Assert.True(expectedBackup.Succeeded, expectedBackup.Error);

            Assert.True(manager.RemoveContact("restore-contact", passphrase));
            Assert.Empty(manager.Contacts);

            var restored = manager.RestoreLatestVerifiedBackup(passphrase);

            Assert.True(restored.Succeeded, restored.Error);
            Assert.True(File.Exists(restored.RestoredBackupPath));
            Assert.NotNull(restored.SafetyBackupPath);
            Assert.True(File.Exists(restored.SafetyBackupPath));
            Assert.Equal("restore-contact", Assert.Single(manager.Contacts).UID);
        }
        finally
        {
            var root = AppDataPaths.Root;
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            AppDataPaths.SetProfileSuffix(null);
        }
    }
}
