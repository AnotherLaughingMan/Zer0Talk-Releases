using System;
using System.IO;
using Xunit;
using Zer0Talk.Services;
using Zer0Talk.Utilities;

namespace Zer0Talk.Tests;

public class UserProfileManagerTests
{
    [Fact]
    public void DiscoverProfiles_IncludesDefaultAndExistingNamedFolders()
    {
        var root = CreateTempDirectory();
        try
        {
            Assert.True(UserProfileManager.TryCreateProfile("testclient", out var created, out _, root));

            var profiles = UserProfileManager.DiscoverProfiles(root);

            Assert.Equal("Default", profiles[0].Name);
            Assert.Contains(profiles, profile => profile.Name == "testclient" && profile.Suffix == "testclient");
            Assert.Equal(created!.DataDirectory, Path.Combine(root, "Zer0Talk-testclient"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void StartupProfile_UsesLastUsedAndAllowsExplicitDefault()
    {
        var root = CreateTempDirectory();
        try
        {
            Assert.True(UserProfileManager.TryCreateProfile("testclient", out _, out _, root));
            UserProfileManager.SetLastUsedProfile("testclient", root);

            Assert.True(UserProfileManager.TryResolveStartupProfile(Array.Empty<string>(), out var lastUsed, out _, root));
            Assert.Equal("testclient", lastUsed);

            Assert.True(UserProfileManager.TryResolveStartupProfile(new[] { "--profile", "Default" }, out var explicitlyDefault, out _));
            Assert.Null(explicitlyDefault);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void CreateProfile_RejectsInvalidAndDuplicateNames()
    {
        var root = CreateTempDirectory();
        try
        {
            Assert.False(UserProfileManager.TryCreateProfile("real user", out _, out _, root));
            Assert.False(UserProfileManager.TryCreateProfile("Default", out _, out _, root));
            Assert.True(UserProfileManager.TryCreateProfile("testclient", out _, out _, root));
            Assert.False(UserProfileManager.TryCreateProfile("testclient", out _, out _, root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void PassphraseBackup_MovesLegacyDefaultFileToProfileNamedPath()
    {
        var root = CreateTempDirectory();
        try
        {
            var documentsRoot = Path.Combine(root, "Documents");
            var appDataRoot = Path.Combine(root, "AppData");
            var legacyPath = Path.Combine(documentsRoot, "Zer0Talk", "passphrase.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
            File.WriteAllText(legacyPath, "old-passphrase");

            var result = ProfilePassphraseBackupService.SaveForProfile(
                "replacement-passphrase",
                profileSuffix: null,
                documentsRoot: documentsRoot,
                appDataRoot: appDataRoot);

            var expectedPath = Path.Combine(documentsRoot, "Zer0Talk", "Profiles", "Default", "passphrase-Default.txt");
            Assert.True(result.Succeeded, result.Error);
            Assert.Equal(expectedPath, result.Path);
            Assert.Equal("replacement-passphrase", File.ReadAllText(expectedPath));
            Assert.False(File.Exists(legacyPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void PassphraseBackup_UsesNamedProfileFolderAndFilename()
    {
        var root = CreateTempDirectory();
        try
        {
            var documentsRoot = Path.Combine(root, "Documents");
            var appDataRoot = Path.Combine(root, "AppData");
            var legacyPath = Path.Combine(appDataRoot, "Zer0Talk-testclient", "passphrase.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
            File.WriteAllText(legacyPath, "old-test-passphrase");

            var result = ProfilePassphraseBackupService.SaveForProfile(
                "testclient-passphrase",
                profileSuffix: "testclient",
                documentsRoot: documentsRoot,
                appDataRoot: appDataRoot);

            var expectedPath = Path.Combine(documentsRoot, "Zer0Talk", "Profiles", "testclient", "passphrase-testclient.txt");
            Assert.True(result.Succeeded, result.Error);
            Assert.Equal(expectedPath, result.Path);
            Assert.Equal("testclient-passphrase", File.ReadAllText(expectedPath));
            Assert.False(File.Exists(legacyPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "Zer0Talk-profile-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
