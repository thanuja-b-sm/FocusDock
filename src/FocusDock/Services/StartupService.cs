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

    public bool TryEnableStartup(bool showDashboardOnStartup, out string? errorMessage)
    {
        if (!TryGetValidatedExecutablePath(out var executablePath, out errorMessage))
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

    private static bool TryGetValidatedExecutablePath(out string executablePath, out string? errorMessage)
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
