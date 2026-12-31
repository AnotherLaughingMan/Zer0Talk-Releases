using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Zer0Talk.Utilities;

public sealed record UserProfileOption(string Name, string? Suffix, string DataDirectory)
{
    public override string ToString() => Name;
}

public static class UserProfileManager
{
    public const int MaximumProfileNameLength = 32;

    public static string CurrentProfileName => GetProfileName(AppDataPaths.ProfileSuffix);

    public static string GetProfileName(string? suffix) => string.IsNullOrWhiteSpace(suffix) ? "Default" : suffix;

    public static string GetProfileDirectory(string? suffix, string? appDataRoot = null)
    {
        var root = appDataRoot ?? AppDataPaths.GetAppDataRoot();
        var folder = string.IsNullOrWhiteSpace(suffix)
            ? AppDataPaths.NewRootName
            : $"{AppDataPaths.NewRootName}-{suffix}";
        return Path.Combine(root, folder);
    }

    public static IReadOnlyList<UserProfileOption> DiscoverProfiles(string? appDataRoot = null)
    {
        var root = appDataRoot ?? AppDataPaths.GetAppDataRoot();
        var profiles = new List<UserProfileOption>
        {
            new("Default", null, GetProfileDirectory(null, root))
        };

        if (!Directory.Exists(root)) return profiles;

        foreach (var directory in Directory.GetDirectories(root, $"{AppDataPaths.NewRootName}-*", SearchOption.TopDirectoryOnly))
        {
            var folderName = Path.GetFileName(directory);
            var suffix = folderName[(AppDataPaths.NewRootName.Length + 1)..];
            if (!TryNormalizeProfileName(suffix, out var normalizedName, out var normalizedSuffix, out _)
                || normalizedSuffix is null
                || !string.Equals(suffix, normalizedSuffix, StringComparison.Ordinal))
            {
                continue;
            }

            profiles.Add(new UserProfileOption(normalizedName, normalizedSuffix, directory));
        }

        return profiles
            .Skip(1)
            .OrderBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase)
            .Prepend(profiles[0])
            .ToArray();
    }

    public static bool TryNormalizeProfileName(
        string? requestedName,
        out string displayName,
        out string? suffix,
        out string error)
    {
        displayName = string.Empty;
        suffix = null;
        error = string.Empty;

        var name = requestedName?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            error = "Enter a profile name.";
            return false;
        }

        if (string.Equals(name, "Default", StringComparison.OrdinalIgnoreCase))
        {
            displayName = "Default";
            return true;
        }

        if (name.Length > MaximumProfileNameLength)
        {
            error = $"Profile names can be at most {MaximumProfileNameLength} characters.";
            return false;
        }

        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '-' && character != '_')
            {
                error = "Use only letters, numbers, hyphens, and underscores in profile names.";
                return false;
            }
        }

        displayName = name;
        suffix = name;
        return true;
    }

    public static bool TryCreateProfile(string? requestedName, out UserProfileOption? profile, out string error, string? appDataRoot = null)
    {
        profile = null;
        if (!TryNormalizeProfileName(requestedName, out var name, out var suffix, out error)) return false;
        if (suffix is null)
        {
            error = "Default already exists and cannot be created as a separate profile.";
            return false;
        }

        var directory = GetProfileDirectory(suffix, appDataRoot);
        if (Directory.Exists(directory))
        {
            error = "A profile with that name already exists.";
            return false;
        }

        try
        {
            Directory.CreateDirectory(directory);
            profile = new UserProfileOption(name, suffix, directory);
            return true;
        }
        catch (Exception ex)
        {
            error = $"Could not create profile folder: {ex.Message}";
            return false;
        }
    }

    public static bool TryResolveStartupProfile(string[] args, out string? suffix, out string error, string? appDataRoot = null)
    {
        suffix = null;
        error = string.Empty;

        for (var index = 0; index < args.Length; index++)
        {
            if (!string.Equals(args[index], "--profile", StringComparison.OrdinalIgnoreCase)) continue;
            if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                error = "The --profile option requires a profile name or 'Default'.";
                return false;
            }

            if (!TryNormalizeProfileName(args[index + 1], out _, out suffix, out error)) return false;
            return true;
        }

        suffix = ReadLastUsedProfile(appDataRoot);
        return true;
    }

    public static string? ReadLastUsedProfile(string? appDataRoot = null)
    {
        try
        {
            var root = appDataRoot ?? AppDataPaths.GetAppDataRoot();
            var statePath = GetProfileStatePath(root);
            if (!File.Exists(statePath)) return null;

            var storedName = File.ReadAllText(statePath).Trim();
            if (string.IsNullOrEmpty(storedName)) return null;
            if (!TryNormalizeProfileName(storedName, out _, out var suffix, out _) || suffix is null) return null;

            return Directory.Exists(GetProfileDirectory(suffix, root)) ? suffix : null;
        }
        catch
        {
            return null;
        }
    }

    public static void SetLastUsedProfile(string? suffix, string? appDataRoot = null)
    {
        var name = GetProfileName(suffix);
        if (!TryNormalizeProfileName(name, out _, out var normalizedSuffix, out var error))
        {
            throw new ArgumentException(error, nameof(suffix));
        }

        var root = appDataRoot ?? AppDataPaths.GetAppDataRoot();
        var statePath = GetProfileStatePath(root);
        var directory = Path.GetDirectoryName(statePath)!;
        Directory.CreateDirectory(directory);
        var tempPath = Path.Combine(directory, $".profile-state-{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllText(tempPath, normalizedSuffix ?? string.Empty);
            File.Move(tempPath, statePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    private static string GetProfileStatePath(string appDataRoot) =>
        Path.Combine(appDataRoot, AppDataPaths.NewRootName, "profile-state.txt");
}
