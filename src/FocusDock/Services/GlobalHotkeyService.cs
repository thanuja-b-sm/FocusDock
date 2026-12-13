using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace FocusDock.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const uint ModNoRepeat = 0x4000;
    public const uint VkSpace = 0x20;

    public const uint DefaultModifiers = ModControl | ModShift;
    public const uint DefaultVirtualKey = VkSpace;
    public const string DefaultShortcutDisplay = "Ctrl+Shift+Space";

    private const int HotkeyId = 0x4644;
    private const int WmHotkey = 0x0312;
    private const int ErrorHotkeyAlreadyRegistered = 1409;
    private static readonly IntPtr HwndMessage = new(-3);

    private HwndSource? _hwndSource;
    private Action? _onHotkeyPressed;
    private bool _disposed;

    public bool IsRegistered { get; private set; }
    public string? RegistrationError { get; private set; }

    public bool TryRegister(Action onHotkeyPressed, out string? errorMessage)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(onHotkeyPressed);

        if (IsRegistered)
        {
            errorMessage = null;
            return true;
        }

        _onHotkeyPressed = onHotkeyPressed;

        HwndSource? source = null;
        try
        {
            var parameters = new HwndSourceParameters("FocusDockGlobalHotkeySink")
            {
                Width = 0,
                Height = 0,
                PositionX = 0,
                PositionY = 0,
                WindowStyle = 0,
                ParentWindow = HwndMessage
            };

            source = new HwndSource(parameters);
            source.AddHook(WndProc);

            if (!RegisterHotKey(source.Handle, HotkeyId, DefaultModifiers | ModNoRepeat, DefaultVirtualKey))
            {
                var errorCode = Marshal.GetLastWin32Error();
                errorMessage = errorCode == ErrorHotkeyAlreadyRegistered
                    ? $"The global shortcut {DefaultShortcutDisplay} is already in use by another application. Quick Add Task remains available from the system tray."
                    : $"Could not register global shortcut {DefaultShortcutDisplay}: {new Win32Exception(errorCode).Message}";

                RegistrationError = errorMessage;
                IsRegistered = false;
                source.RemoveHook(WndProc);
                source.Dispose();
                _onHotkeyPressed = null;
                return false;
            }

            _hwndSource = source;
            IsRegistered = true;
            RegistrationError = null;
            errorMessage = null;
            return true;
        }
        catch (Exception ex)
        {
            if (source is not null)
            {
                source.RemoveHook(WndProc);
                source.Dispose();
            }

            _onHotkeyPressed = null;
            IsRegistered = false;
            errorMessage = $"Could not initialize global shortcut {DefaultShortcutDisplay}: {ex.Message}";
            RegistrationError = errorMessage;
            return false;
        }
    }

    public void Unregister()
    {
        if (_hwndSource is not null)
        {
            if (IsRegistered && !_hwndSource.IsDisposed)
            {
                UnregisterHotKey(_hwndSource.Handle, HotkeyId);
            }

            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _hwndSource = null;
        }

        IsRegistered = false;
        _onHotkeyPressed = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        Unregister();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            _onHotkeyPressed?.Invoke();
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
