using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Zer0Talk.Containers;
using Zer0Talk.Models;
using Zer0Talk.Utilities;
using Xunit;

namespace Zer0Talk.Tests;

public sealed class MessageRateLimitSettingsTests
{
    [Fact]
    public void AppSettings_DefaultsMatchTheInitialProtectionPolicy()
    {
        var settings = new AppSettings();

        Assert.Equal(5, settings.UnverifiedMessageMaxPerWindow);
        Assert.Equal(1, settings.UnverifiedMessageWindowMinutes);
        Assert.Equal(10, settings.UnverifiedMessageMuteThreshold);
        Assert.Equal(1, settings.UnverifiedMessageMuteBaseHours);
        Assert.Equal(1, settings.UnverifiedMessageMuteAdditionalHours);
    }

    [Fact]
    public void ActivePeerMuteDeadline_RoundTripsInsideEncryptedSettings()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Zer0Talk-rate-limit-test-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.p2e");
        const string passphrase = "rate-limit-settings-test";
        var untilUtc = DateTime.UtcNow.AddHours(3);

        try
        {
            var settings = new AppSettings();
            settings.UnverifiedContactMuteUntilUtc["peer-uid"] = untilUtc;
            var plainBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(settings, SerializationDefaults.Indented));
            var container = new P2EContainer();
            container.SaveFile(path, plainBytes, passphrase);

            var restoredBytes = container.LoadFile(path, passphrase);
            var restored = JsonSerializer.Deserialize<AppSettings>(restoredBytes);

            Assert.NotNull(restored);
            Assert.Equal(untilUtc, restored.UnverifiedContactMuteUntilUtc["peer-uid"]);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }
}
