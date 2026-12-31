using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Zer0Talk.Utilities;
using Zer0Talk.Views;

namespace Zer0Talk.Services;

public static class ProfileRestartService
{
    public static bool IsRestarting { get; private set; }

    public static bool TryRestartToProfile(string? profileSuffix, WindowBase? switcherOwner, out string? error)
    {
        error = null;
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            error = "The desktop application lifetime is unavailable.";
            return false;
        }

        var previousProfile = UserProfileManager.ReadLastUsedProfile();
        try
        {
            UserProfileManager.SetLastUsedProfile(profileSuffix);
            var startInfo = CreateStartInfo(profileSuffix);
            if (Process.Start(startInfo) is null) throw new InvalidOperationException("The new profile process did not start.");

            if (switcherOwner is UnlockWindow unlockWindow) unlockWindow.AllowCloseForRestart();
            if (switcherOwner is AccountCreationWindow accountCreationWindow) accountCreationWindow.AllowCloseForRestart();
            IsRestarting = true;
            AppServices.IsShutdownRequested = true;
            desktop.Shutdown();
            return true;
        }
        catch (Exception ex)
        {
            IsRestarting = false;
            try { UserProfileManager.SetLastUsedProfile(previousProfile); } catch { }
            error = ex.Message;
            return false;
        }
    }

    private static ProcessStartInfo CreateStartInfo(string? profileSuffix)
    {
        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            executablePath = Process.GetCurrentProcess().MainModule?.FileName;
        }
        if (string.IsNullOrWhiteSpace(executablePath)) throw new InvalidOperationException("Could not determine the application executable path.");

        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false
        };

        if (string.Equals(Path.GetFileNameWithoutExtension(executablePath), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            var entryAssembly = Assembly.GetEntryAssembly()?.Location;
            if (string.IsNullOrWhiteSpace(entryAssembly)) throw new InvalidOperationException("Could not resolve the application assembly for restart.");
            startInfo.ArgumentList.Add(entryAssembly);
        }

        var currentArguments = Environment.GetCommandLineArgs();
        for (var index = 1; index < currentArguments.Length; index++)
        {
            if (string.Equals(currentArguments[index], "--profile", StringComparison.OrdinalIgnoreCase))
            {
                index++;
                continue;
            }

            startInfo.ArgumentList.Add(currentArguments[index]);
        }

        startInfo.ArgumentList.Add("--profile");
        startInfo.ArgumentList.Add(profileSuffix ?? "Default");
        return startInfo;
    }
}
