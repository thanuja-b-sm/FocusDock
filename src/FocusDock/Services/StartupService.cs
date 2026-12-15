using System.IO;
using System.Security;
using Microsoft.Win32;

namespace FocusDock.Services;

public sealed class StartupService
{
    public const string StartHiddenArgument = "--start-hidden";

    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupApprovedRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "FocusDock";
    private const string StartupShortcutFileName = "FocusDock.lnk";
    private const int MaxRunCommandLength = 260;

    private static readonly HashSet<string> DisallowedHostExecutables = new(StringComparer.OrdinalIgnoreCase)
    {
        "dotnet.exe",
        "powershell.exe",
        "pwsh.exe",
        "cmd.exe",
        "wscript.exe",
        "cscript.exe"
    };

    public bool IsStartupEnabled()
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var value = runKey?.GetValue(ValueName) as string;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            return !IsDisabledByWindowsStartupApproved();
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    public void ReconcileExistingRegistration(bool showDashboardOnStartup)
    {
        try
        {
            RemoveLegacyStartupShortcutIfPresent();

            if (IsDisabledByWindowsStartupApproved())
            {
                return;
            }

            using var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            var existingValue = runKey?.GetValue(ValueName) as string;
            if (runKey is null || string.IsNullOrWhiteSpace(existingValue))
            {
                return;
            }

            if (!TryResolveStartupExecutablePath(out var targetExePath, out _))
            {
                return;
            }

            var existingExePath = ExtractExecutablePath(existingValue);
            var targetIsDebug = IsDebugBuildPath(targetExePath);
            var existingIsValidNonDebug = !string.IsNullOrWhiteSpace(existingExePath) &&
                                          File.Exists(existingExePath) &&
                                          !IsDebugBuildPath(existingExePath) &&
                                          !IsTemporaryPath(existingExePath);

            // Never replace a valid production/Release startup entry with a Debug build.
            if (targetIsDebug && existingIsValidNonDebug)
            {
                return;
            }

            var desiredCommand = BuildStartupCommand(targetExePath, showDashboardOnStartup);
            if (desiredCommand.Length > MaxRunCommandLength)
            {
                return;
            }

            if (!string.Equals(existingValue.Trim(), desiredCommand, StringComparison.OrdinalIgnoreCase))
            {
                runKey.SetValue(ValueName, desiredCommand, RegistryValueKind.String);
            }
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // Startup reconciliation is best-effort and must never block app launch.
        }
    }

    public bool TryEnableStartup(bool showDashboardOnStartup, out string? errorMessage)
    {
        if (!TryResolveStartupExecutablePath(out var executablePath, out errorMessage))
        {
            return false;
        }

        var command = BuildStartupCommand(executablePath, showDashboardOnStartup);
        if (command.Length > MaxRunCommandLength)
        {
            errorMessage = $"The startup command exceeds Windows' {MaxRunCommandLength}-character Run key limit ({command.Length} characters). Move FocusDock to a shorter path.";
            return false;
        }

        try
        {
            if (IsDisabledByWindowsStartupApproved())
            {
                errorMessage = "FocusDock startup is currently disabled in Windows Settings (Apps > Startup) or Task Manager. Re-enable it there to allow automatic startup.";
                return false;
            }

            RemoveLegacyStartupShortcutIfPresent();

            using var runKey = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (runKey is null)
            {
                errorMessage = "Unable to open the current user's Windows startup registry key.";
                return false;
            }

            var existing = runKey.GetValue(ValueName) as string;
            if (!string.Equals(existing, command, StringComparison.Ordinal))
            {
                runKey.SetValue(ValueName, command, RegistryValueKind.String);
            }

            errorMessage = null;
            return true;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            errorMessage = $"Unable to update Windows startup registration: {ex.Message}";
            return false;
        }
    }

    public bool TryDisableStartup(out string? errorMessage)
    {
        try
        {
            RemoveLegacyStartupShortcutIfPresent();

            using var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (runKey is null)
            {
                errorMessage = null;
                return true;
            }

            if (runKey.GetValue(ValueName) is not null)
            {
                runKey.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            errorMessage = null;
            return true;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            errorMessage = $"Unable to remove Windows startup registration: {ex.Message}";
            return false;
        }
    }

    public bool TrySyncRegistrationIfEnabled(bool showDashboardOnStartup, out string? errorMessage)
    {
        if (!IsStartupEnabled())
        {
            errorMessage = null;
            return true;
        }

        return TryEnableStartup(showDashboardOnStartup, out errorMessage);
    }

    private static string BuildStartupCommand(string executablePath, bool showDashboardOnStartup) =>
        showDashboardOnStartup
            ? $"\"{executablePath}\""
            : $"\"{executablePath}\" {StartHiddenArgument}";

    private static bool TryResolveStartupExecutablePath(out string executablePath, out string? errorMessage)
    {
        executablePath = string.Empty;

        if (!TryGetValidatedCurrentProcessPath(out var currentPath, out errorMessage))
        {
            return false;
        }

        if (IsTemporaryPath(currentPath))
        {
            var installedFallback = GetInstalledExecutablePath();
            if (File.Exists(installedFallback))
            {
                executablePath = installedFallback;
                errorMessage = null;
                return true;
            }

            errorMessage = "Automatic startup cannot be registered from a temporary directory.";
            return false;
        }

        if (IsDebugBuildPath(currentPath))
        {
            var installedPath = GetInstalledExecutablePath();
            if (File.Exists(installedPath))
            {
                executablePath = installedPath;
                errorMessage = null;
                return true;
            }
        }

        executablePath = currentPath;
        errorMessage = null;
        return true;
    }

    private static bool TryGetValidatedCurrentProcessPath(out string executablePath, out string? errorMessage)
    {
        executablePath = string.Empty;
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath) || !Path.IsPathRooted(processPath))
        {
            errorMessage = "Could not determine a valid executable path for FocusDock.";
            return false;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(processPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            errorMessage = $"Invalid FocusDock executable path: {ex.Message}";
            return false;
        }

        if (!File.Exists(fullPath))
        {
            errorMessage = "The FocusDock executable file could not be found on disk.";
            return false;
        }

        if (!string.Equals(Path.GetExtension(fullPath), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            errorMessage = "Automatic startup requires a compiled Windows executable (.exe).";
            return false;
        }

        var fileName = Path.GetFileName(fullPath);
        if (DisallowedHostExecutables.Contains(fileName))
        {
            errorMessage = $"Refusing to register host process '{fileName}' as FocusDock's Windows startup entry.";
            return false;
        }

        executablePath = fullPath;
        errorMessage = null;
        return true;
    }

    private static string GetInstalledExecutablePath()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            var programFilesExe = Path.Combine(programFiles, "FocusDock", "FocusDock.exe");
            if (File.Exists(programFilesExe))
            {
                return programFilesExe;
            }
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "Programs", "FocusDock", "FocusDock.exe");
    }

    private static bool IsDebugBuildPath(string path) =>
        path.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(@"/bin/Debug/", StringComparison.OrdinalIgnoreCase);

    private static bool IsTemporaryPath(string path)
    {
        var tempPath = Path.GetFullPath(Path.GetTempPath());
        return path.StartsWith(tempPath, StringComparison.OrdinalIgnoreCase) ||
               path.Contains(@"\Temp\", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractExecutablePath(string command)
    {
        var trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            var endQuote = trimmed.IndexOf('"', 1);
            return endQuote > 1 ? trimmed[1..endQuote] : null;
        }

        var firstSpace = trimmed.IndexOf(' ');
        return firstSpace > 0 ? trimmed[..firstSpace] : trimmed;
    }

    private static void RemoveLegacyStartupShortcutIfPresent()
    {
        try
        {
            var startupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if (string.IsNullOrWhiteSpace(startupFolder))
            {
                return;
            }

            var shortcutPath = Path.Combine(startupFolder, StartupShortcutFileName);
            if (File.Exists(shortcutPath))
            {
                File.Delete(shortcutPath);
            }
        }
        catch
        {
            // Ignore cleanup errors for optional legacy Startup folder shortcuts.
        }
    }

    private static bool IsDisabledByWindowsStartupApproved()
    {
        try
        {
            using var approvedKey = Registry.CurrentUser.OpenSubKey(StartupApprovedRunKeyPath, writable: false);
            if (approvedKey?.GetValue(ValueName) is byte[] data && data.Length >= 1)
            {
                // Windows marks StartupApproved entries disabled with an odd status byte (e.g. 0x03).
                return (data[0] & 0x01) == 0x01;
            }
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // Ignore inability to read StartupApproved metadata.
        }

        return false;
    }
}
