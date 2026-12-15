using System.Runtime.InteropServices;
using Microsoft.Windows.ApplicationModel.DynamicDependency;

namespace FocusDock.Services;

public sealed class RuntimeBootstrapHelper : IDisposable
{
    private bool _disposed;

    public bool IsInitialized { get; private set; }
    public string? ErrorMessage { get; private set; }

    public bool TryInitialize()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (IsInitialized)
        {
            return true;
        }

        try
        {
            var majorMinor = global::Microsoft.WindowsAppSDK.Release.MajorMinor;
            var versionTag = global::Microsoft.WindowsAppSDK.Release.VersionTag;
            var targetVersion = new PackageVersion(global::Microsoft.WindowsAppSDK.Runtime.Version.UInt64);

            if (Bootstrap.TryInitialize(
                    majorMinor,
                    versionTag,
                    targetVersion,
                    Bootstrap.InitializeOptions.None,
                    out var hresult))
            {
                IsInitialized = true;
                ErrorMessage = null;
                return true;
            }

            // Allow compatible 2.7.x servicing releases (e.g. 2.7.0.0 installed alongside SDK 2.7.2).
            var minimumCompatibleVersion = new PackageVersion(
                global::Microsoft.WindowsAppSDK.Runtime.Version.Major,
                global::Microsoft.WindowsAppSDK.Runtime.Version.Minor,
                0,
                0);

            if (Bootstrap.TryInitialize(
                    majorMinor,
                    versionTag,
                    minimumCompatibleVersion,
                    Bootstrap.InitializeOptions.None,
                    out hresult))
            {
                IsInitialized = true;
                ErrorMessage = null;
                return true;
            }

            var win32Message = Marshal.GetExceptionForHR(hresult)?.Message;
            ErrorMessage = string.IsNullOrWhiteSpace(win32Message)
                ? $"Windows App Runtime initialization failed (HRESULT 0x{hresult:X8})."
                : $"Windows App Runtime initialization failed (HRESULT 0x{hresult:X8}): {win32Message}";
            return false;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Windows App Runtime initialization failed: {ex.Message}";
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        if (IsInitialized)
        {
            try
            {
                Bootstrap.Shutdown();
            }
            catch
            {
                // Ignore bootstrap shutdown exceptions during process exit.
            }
            IsInitialized = false;
        }
    }
}
