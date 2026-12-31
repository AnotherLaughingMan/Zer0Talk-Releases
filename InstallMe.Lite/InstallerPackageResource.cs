using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;

namespace InstallMe.Lite;

internal static class InstallerPackageResource
{
    public static Stream? OpenEmbedded(Assembly assembly, string resourceName)
    {
        if (string.IsNullOrWhiteSpace(resourceName)) return null;

        var manifestName = assembly.GetManifestResourceNames().FirstOrDefault(name =>
            name.Equals(resourceName, StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("." + resourceName, StringComparison.OrdinalIgnoreCase));
        return manifestName is null ? null : assembly.GetManifestResourceStream(manifestName);
    }

    public static bool Validate(string resourceName, string executableName, out string error)
    {
        error = string.Empty;
        try
        {
            using var stream = OpenEmbedded(Assembly.GetExecutingAssembly(), resourceName);
            if (stream is null)
            {
                error = $"Embedded package resource '{resourceName}' is missing.";
                return false;
            }

            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            var expectedExecutable = Path.GetFileName(executableName ?? string.Empty);
            if (!archive.Entries.Any(entry =>
                    string.Equals(Path.GetFileName(entry.FullName.Replace('/', Path.DirectorySeparatorChar)),
                        expectedExecutable, StringComparison.OrdinalIgnoreCase)))
            {
                error = $"Embedded package '{resourceName}' does not contain '{expectedExecutable}'.";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = $"Embedded package '{resourceName}' could not be validated: {ex.Message}";
            return false;
        }
    }
}
