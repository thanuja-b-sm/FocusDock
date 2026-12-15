using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using FocusDock.Models;

namespace FocusDock.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const uint ModNoRepeat = 0x4000;
    public const uint VkSpace = 0x20;

    public const uint DefaultModifiers = ShortcutSettings.DefaultModifiers;
    public const uint DefaultVirtualKey = ShortcutSettings.DefaultVirtualKey;
    public const string DefaultShortcutDisplay = ShortcutSettings.DefaultDisplayText;

    private const int HotkeyId = 0x4644;
    private const int WmHotkey = 0x0312;
    private const int ErrorHotkeyAlreadyRegistered = 1409;
    private static readonly IntPtr HwndMessage = new(-3);

    private HwndSource? _hwndSource;
    private Action? _onHotkeyPressed;
    private bool _disposed;

    public bool IsRegistered { get; private set; }
    public uint ActiveModifiers { get; private set; } = DefaultModifiers;
    public uint ActiveVirtualKey { get; private set; } = DefaultVirtualKey;
    public string ActiveShortcutDisplay { get; private set; } = DefaultShortcutDisplay;
    public string? RegistrationError { get; private set; }

    public bool TryRegister(Action onHotkeyPressed, out string? errorMessage) =>
        TryRegister(onHotkeyPressed, DefaultModifiers, DefaultVirtualKey, DefaultShortcutDisplay, out errorMessage);

    public bool TryRegister(
        Action onHotkeyPressed,
        uint modifiers,
        uint virtualKey,
        string shortcutDisplay,
        out string? errorMessage)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(onHotkeyPressed);

        if (IsRegistered)
        {
            errorMessage = null;
            return true;
        }

        _onHotkeyPressed = onHotkeyPressed;
        ActiveModifiers = modifiers;
        ActiveVirtualKey = virtualKey;
        ActiveShortcutDisplay = string.IsNullOrWhiteSpace(shortcutDisplay) ? DefaultShortcutDisplay : shortcutDisplay;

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

            if (!RegisterHotKey(source.Handle, HotkeyId, modifiers | ModNoRepeat, virtualKey))
            {
                var errorCode = Marshal.GetLastWin32Error();
                errorMessage = FormatRegistrationError(ActiveShortcutDisplay, errorCode);

                RegistrationError = errorMessage;
                IsRegistered = false;
                source.RemoveHook(WndProc);
                source.Dispose();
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

            IsRegistered = false;
            errorMessage = $"Could not initialize global shortcut {ActiveShortcutDisplay}: {ex.Message}";
            RegistrationError = errorMessage;
            return false;
        }
    }

    public bool TryUpdateShortcut(
        uint newModifiers,
        uint newVirtualKey,
        string newDisplayText,
        out string? errorMessage)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (IsRegistered &&
            ActiveModifiers == newModifiers &&
            ActiveVirtualKey == newVirtualKey)
        {
            ActiveShortcutDisplay = newDisplayText;
            errorMessage = null;
            return true;
        }

        if (_hwndSource is null || _hwndSource.IsDisposed)
        {
            var callback = _onHotkeyPressed;
            if (callback is null)
            {
                errorMessage = "Global shortcut listener is not initialized.";
                return false;
            }

            return TryRegister(callback, newModifiers, newVirtualKey, newDisplayText, out errorMessage);
        }

        var oldModifiers = ActiveModifiers;
        var oldKey = ActiveVirtualKey;
        var oldDisplay = ActiveShortcutDisplay;
        var wasRegistered = IsRegistered;

        if (wasRegistered)
        {
            UnregisterHotKey(_hwndSource.Handle, HotkeyId);
            IsRegistered = false;
        }

        if (RegisterHotKey(_hwndSource.Handle, HotkeyId, newModifiers | ModNoRepeat, newVirtualKey))
        {
            ActiveModifiers = newModifiers;
            ActiveVirtualKey = newVirtualKey;
            ActiveShortcutDisplay = newDisplayText;
            IsRegistered = true;
            RegistrationError = null;
            errorMessage = null;
            return true;
        }

        var errorCode = Marshal.GetLastWin32Error();
        errorMessage = FormatRegistrationError(newDisplayText, errorCode);

        // Roll back to the previous shortcut if the new one failed.
        if (wasRegistered && RegisterHotKey(_hwndSource.Handle, HotkeyId, oldModifiers | ModNoRepeat, oldKey))
        {
            ActiveModifiers = oldModifiers;
            ActiveVirtualKey = oldKey;
            ActiveShortcutDisplay = oldDisplay;
            IsRegistered = true;
            RegistrationError = null;
        }
        else
        {
            RegistrationError = errorMessage;
        }

        return false;
    }

    public static bool TryParseWpfShortcut(
        ModifierKeys modifiers,
        Key key,
        out uint win32Modifiers,
        out uint win32VirtualKey,
        out string displayText,
        out string? validationError)
    {
        win32Modifiers = 0;
        win32VirtualKey = 0;
        displayText = string.Empty;

        if (IsModifierOnlyKey(key))
        {
            validationError = "Press a non-modifier key together with Ctrl, Alt, or Shift.";
            return false;
        }

        if ((modifiers & ModifierKeys.Windows) == ModifierKeys.Windows)
        {
            validationError = "Windows key shortcuts are reserved by the operating system.";
            return false;
        }

        var hasCtrl = (modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        var hasAlt = (modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
        var hasShift = (modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

        if (!hasCtrl && !hasAlt && !hasShift)
        {
            validationError = "Include at least one modifier key (Ctrl, Alt, or Shift).";
            return false;
        }

        if (hasAlt && !hasCtrl && !hasShift && key == Key.F4)
        {
            validationError = "Alt+F4 is reserved for closing windows.";
            return false;
        }

        if (key is Key.Escape or Key.Tab or Key.Enter or Key.Return or Key.Back or Key.Delete
            or Key.PrintScreen or Key.CapsLock or Key.NumLock or Key.Scroll)
        {
            validationError = $"Key '{key}' cannot be used as a global shortcut.";
            return false;
        }

        var virtualKey = KeyInterop.VirtualKeyFromKey(key);
        if (virtualKey <= 0)
        {
            validationError = "Unsupported key for global shortcut registration.";
            return false;
        }

        var parts = new List<string>();
        if (hasCtrl)
        {
            win32Modifiers |= ModControl;
            parts.Add("Ctrl");
        }
        if (hasAlt)
        {
            win32Modifiers |= ModAlt;
            parts.Add("Alt");
        }
        if (hasShift)
        {
            win32Modifiers |= ModShift;
            parts.Add("Shift");
        }

        parts.Add(FormatKeyName(key));
        win32VirtualKey = (uint)virtualKey;
        displayText = string.Join("+", parts);
        validationError = null;
        return true;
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

    private static string FormatRegistrationError(string display, int errorCode) =>
        errorCode == ErrorHotkeyAlreadyRegistered
            ? $"The global shortcut {display} is already in use by another application. Quick Add Task remains available from the system tray."
            : $"Could not register global shortcut {display}: {new Win32Exception(errorCode).Message}";

    private static bool IsModifierOnlyKey(Key key) =>
        key is Key.LeftCtrl or Key.RightCtrl
            or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt
            or Key.LWin or Key.RWin
            or Key.System or Key.None;

    private static string FormatKeyName(Key key) =>
        key switch
        {
            >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => $"Num{key - Key.NumPad0}",
            Key.OemPlus => "+",
            Key.OemMinus => "-",
            Key.OemComma => ",",
            Key.OemPeriod => ".",
            Key.OemQuestion => "/",
            Key.OemSemicolon => ";",
            Key.OemQuotes => "'",
            Key.OemOpenBrackets => "[",
            Key.OemCloseBrackets => "]",
            Key.OemPipe => "\\",
            Key.OemTilde => "`",
            _ => key.ToString()
        };

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
