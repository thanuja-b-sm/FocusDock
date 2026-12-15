using System.Reflection;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusDock.Models;
using FocusDock.Services;

namespace FocusDock.ViewModels;

public sealed record NamedOption<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

public partial class SettingsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly SettingsService _settingsService;
    private readonly StartupService _startupService;
    private readonly GlobalHotkeyService _hotkeyService;
    private readonly Action _applyWindowPreferences;
    private readonly Action _resetWindowPosition;
    private readonly Func<bool, Task> _applyRemindersEnabledAsync;
    private readonly Action _notifyNotificationPreferencesUpdated;
    private readonly Action<bool, string, string?> _updateTrayShortcutState;

    private bool _isInitializing = true;
    private string? _lastSettingsSaveError;

    public IReadOnlyList<NamedOption<string>> CloseActionOptions { get; } =
    [
        new("Minimize to tray", WindowSettings.CloseActionMinimizeToTray),
        new("Exit application", WindowSettings.CloseActionExitApplication)
    ];

    public IReadOnlyList<NamedOption<string>> ThemeOptions { get; } =
    [
        new("Dark", AppearanceSettings.ThemeDark),
        new("Light", AppearanceSettings.ThemeLight)
    ];

    public IReadOnlyList<NamedOption<TaskPriority>> PriorityOptions { get; } =
    [
        new("Low", TaskPriority.Low),
        new("Medium", TaskPriority.Medium),
        new("High", TaskPriority.High)
    ];

    public IReadOnlyList<ReminderOption> ReminderOptions { get; }

    public string AppName => "FocusDock";
    public string AppVersion { get; }
    public string AppDescription => "A lightweight local-first Windows desktop productivity assistant.";
    public string DatabasePath { get; }
    public string CopyrightText => "Copyright © 2026 Junox Labs";

    [ObservableProperty]
    private bool startWithWindows;

    [ObservableProperty]
    private bool startHiddenInTray;

    [ObservableProperty]
    private NamedOption<string> selectedCloseAction;

    [ObservableProperty]
    private bool rememberWindowPosition;

    [ObservableProperty]
    private bool restorePreviousPosition;

    [ObservableProperty]
    private NamedOption<string> selectedTheme;

    [ObservableProperty]
    private double windowOpacity;

    public string WindowOpacityLabel => $"{Math.Round(WindowOpacity * 100):0}%";

    [ObservableProperty]
    private NamedOption<TaskPriority> selectedDefaultPriority;

    [ObservableProperty]
    private ReminderOption selectedDefaultReminder;

    [ObservableProperty]
    private string shortcutDisplayText;

    [ObservableProperty]
    private bool isCapturingShortcut;

    [ObservableProperty]
    private string shortcutStatusText;

    [ObservableProperty]
    private bool hasShortcutError;

    [ObservableProperty]
    private bool notificationsEnabled;

    [ObservableProperty]
    private bool remindersEnabled;

    [ObservableProperty]
    private bool soundEnabled;

    [ObservableProperty]
    private string? statusMessage;

    [ObservableProperty]
    private bool isStatusError;

    public SettingsViewModel(
        AppSettings settings,
        SettingsService settingsService,
        StartupService startupService,
        GlobalHotkeyService hotkeyService,
        string databasePath,
        Action applyWindowPreferences,
        Action resetWindowPosition,
        Func<bool, Task> applyRemindersEnabledAsync,
        Action notifyNotificationPreferencesUpdated,
        Action<bool, string, string?> updateTrayShortcutState)
    {
        _settings = settings;
        _settingsService = settingsService;
        _startupService = startupService;
        _hotkeyService = hotkeyService;
        DatabasePath = databasePath;
        _applyWindowPreferences = applyWindowPreferences;
        _resetWindowPosition = resetWindowPosition;
        _applyRemindersEnabledAsync = applyRemindersEnabledAsync;
        _notifyNotificationPreferencesUpdated = notifyNotificationPreferencesUpdated;
        _updateTrayShortcutState = updateTrayShortcutState;

        AppVersion = ResolveApplicationVersion();
        ReminderOptions = TaskInputHelper.GetReminderOptions(_settings.TaskDefaults.DefaultReminderMinutesBefore);

        startWithWindows = _startupService.IsStartupEnabled();
        startHiddenInTray = !_settings.Startup.ShowDashboardOnStartup;
        selectedCloseAction = CloseActionOptions.FirstOrDefault(o =>
            string.Equals(o.Value, _settings.Window.CloseAction, StringComparison.OrdinalIgnoreCase))
            ?? CloseActionOptions[0];
        rememberWindowPosition = _settings.Window.RememberPosition;
        restorePreviousPosition = _settings.Window.RestorePreviousPosition;

        selectedTheme = ThemeOptions.FirstOrDefault(o =>
            string.Equals(o.Value, _settings.Appearance.Theme, StringComparison.OrdinalIgnoreCase))
            ?? ThemeOptions[0];
        windowOpacity = _settings.Window.Opacity;

        selectedDefaultPriority = PriorityOptions.FirstOrDefault(o => o.Value == _settings.TaskDefaults.DefaultPriority)
            ?? PriorityOptions[1];
        selectedDefaultReminder = ReminderOptions.FirstOrDefault(o => o.MinutesBefore == _settings.TaskDefaults.DefaultReminderMinutesBefore)
            ?? ReminderOptions[0];

        shortcutDisplayText = _settings.Shortcut.DisplayText;
        hasShortcutError = !_hotkeyService.IsRegistered;
        shortcutStatusText = _hotkeyService.IsRegistered
            ? $"Active global shortcut: {_hotkeyService.ActiveShortcutDisplay}"
            : _hotkeyService.RegistrationError ?? "Global shortcut is currently unavailable.";

        notificationsEnabled = _settings.Notifications.NotificationsEnabled;
        remindersEnabled = _settings.Notifications.RemindersEnabled;
        soundEnabled = _settings.Notifications.SoundEnabled;

        _isInitializing = false;
    }

    public void RefreshExternalStates()
    {
        _isInitializing = true;
        try
        {
            StartWithWindows = _startupService.IsStartupEnabled();
            StartHiddenInTray = !_settings.Startup.ShowDashboardOnStartup;
            ShortcutDisplayText = _settings.Shortcut.DisplayText;
            HasShortcutError = !_hotkeyService.IsRegistered;
            ShortcutStatusText = _hotkeyService.IsRegistered
                ? $"Active global shortcut: {_hotkeyService.ActiveShortcutDisplay}"
                : _hotkeyService.RegistrationError ?? "Global shortcut is currently unavailable.";
        }
        finally
        {
            _isInitializing = false;
        }
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (_isInitializing)
        {
            return;
        }

        ClearStatus();
        var ok = value
            ? _startupService.TryEnableStartup(_settings.Startup.ShowDashboardOnStartup, out var error)
            : _startupService.TryDisableStartup(out error);

        var actualState = _startupService.IsStartupEnabled();
        if (!ok && !string.IsNullOrWhiteSpace(error))
        {
            SetStatus(error, isError: true);
        }

        if (actualState != value)
        {
            _isInitializing = true;
            StartWithWindows = actualState;
            _isInitializing = false;
        }
    }

    partial void OnStartHiddenInTrayChanged(bool value)
    {
        if (_isInitializing)
        {
            return;
        }

        ClearStatus();
        _settings.Startup.ShowDashboardOnStartup = !value;
        SaveSettings();

        if (!_startupService.TrySyncRegistrationIfEnabled(_settings.Startup.ShowDashboardOnStartup, out var error) &&
            !string.IsNullOrWhiteSpace(error))
        {
            SetStatus(error, isError: true);
        }
    }

    partial void OnSelectedCloseActionChanged(NamedOption<string> value)
    {
        if (_isInitializing || value is null)
        {
            return;
        }

        _settings.Window.CloseAction = value.Value;
        SaveSettings();
    }

    partial void OnRememberWindowPositionChanged(bool value)
    {
        if (_isInitializing)
        {
            return;
        }

        _settings.Window.RememberPosition = value;
        SaveSettings();
    }

    partial void OnRestorePreviousPositionChanged(bool value)
    {
        if (_isInitializing)
        {
            return;
        }

        _settings.Window.RestorePreviousPosition = value;
        SaveSettings();
    }

    partial void OnSelectedThemeChanged(NamedOption<string> value)
    {
        if (_isInitializing || value is null)
        {
            return;
        }

        _settings.Appearance.Theme = value.Value;
        SaveSettings();
        ThemeService.ApplyTheme(value.Value);
    }

    partial void OnWindowOpacityChanged(double value)
    {
        OnPropertyChanged(nameof(WindowOpacityLabel));
        if (_isInitializing)
        {
            return;
        }

        _settings.Window.Opacity = Math.Clamp(value, WindowSettings.MinOpacity, WindowSettings.MaxOpacity);
        SaveSettings();
        _applyWindowPreferences();
    }

    partial void OnSelectedDefaultPriorityChanged(NamedOption<TaskPriority> value)
    {
        if (_isInitializing || value is null)
        {
            return;
        }

        _settings.TaskDefaults.DefaultPriority = value.Value;
        SaveSettings();
    }

    partial void OnSelectedDefaultReminderChanged(ReminderOption value)
    {
        if (_isInitializing || value is null)
        {
            return;
        }

        _settings.TaskDefaults.DefaultReminderMinutesBefore = value.MinutesBefore;
        SaveSettings();
    }

    partial void OnNotificationsEnabledChanged(bool value)
    {
        if (_isInitializing)
        {
            return;
        }

        _settings.Notifications.NotificationsEnabled = value;
        SaveSettings();
        _notifyNotificationPreferencesUpdated();
    }

    partial void OnRemindersEnabledChanged(bool value)
    {
        if (_isInitializing)
        {
            return;
        }

        _settings.Notifications.RemindersEnabled = value;
        SaveSettings();
        _ = _applyRemindersEnabledAsync(value);
    }

    partial void OnSoundEnabledChanged(bool value)
    {
        if (_isInitializing)
        {
            return;
        }

        _settings.Notifications.SoundEnabled = value;
        SaveSettings();
    }

    [RelayCommand]
    private void ResetWindowPosition()
    {
        _resetWindowPosition();
        SetStatus("Dashboard restored to default right-side position.", isError: false);
    }

    [RelayCommand]
    private void BeginShortcutCapture()
    {
        IsCapturingShortcut = true;
        HasShortcutError = false;
        ShortcutStatusText = "Press the new shortcut combination (Esc to cancel)...";
    }

    public void CancelShortcutCapture()
    {
        IsCapturingShortcut = false;
        HasShortcutError = !_hotkeyService.IsRegistered;
        ShortcutStatusText = _hotkeyService.IsRegistered
            ? $"Active global shortcut: {_hotkeyService.ActiveShortcutDisplay}"
            : _hotkeyService.RegistrationError ?? "Global shortcut is currently unavailable.";
    }

    public void ApplyCapturedShortcut(ModifierKeys modifiers, Key key)
    {
        if (!GlobalHotkeyService.TryParseWpfShortcut(
                modifiers,
                key,
                out var win32Modifiers,
                out var win32Key,
                out var displayText,
                out var validationError))
        {
            HasShortcutError = true;
            ShortcutStatusText = validationError ?? "Invalid shortcut combination.";
            return;
        }

        IsCapturingShortcut = false;
        ApplyShortcutChange(win32Modifiers, win32Key, displayText);
    }

    [RelayCommand]
    private void RestoreDefaultShortcut()
    {
        IsCapturingShortcut = false;
        ApplyShortcutChange(
            ShortcutSettings.DefaultModifiers,
            ShortcutSettings.DefaultVirtualKey,
            ShortcutSettings.DefaultDisplayText);
    }

    private void ApplyShortcutChange(uint modifiers, uint virtualKey, string displayText)
    {
        if (_hotkeyService.TryUpdateShortcut(modifiers, virtualKey, displayText, out var errorMessage))
        {
            _settings.Shortcut.Modifiers = modifiers;
            _settings.Shortcut.VirtualKey = virtualKey;
            _settings.Shortcut.DisplayText = displayText;
            SaveSettings();

            ShortcutDisplayText = displayText;
            HasShortcutError = false;
            ShortcutStatusText = $"Active global shortcut: {displayText}";
            _updateTrayShortcutState(true, displayText, null);
        }
        else
        {
            HasShortcutError = true;
            ShortcutStatusText = errorMessage ?? $"Could not register {displayText}.";
            _updateTrayShortcutState(_hotkeyService.IsRegistered, _hotkeyService.ActiveShortcutDisplay, _hotkeyService.RegistrationError);
        }
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        IsStatusError = isError;
    }

    private void SaveSettings()
    {
        var error = _settingsService.Save(_settings);
        if (!string.IsNullOrWhiteSpace(error))
        {
            _lastSettingsSaveError = error;
            SetStatus(error, isError: true);
            return;
        }

        if (_lastSettingsSaveError is not null &&
            string.Equals(StatusMessage, _lastSettingsSaveError, StringComparison.Ordinal))
        {
            ClearStatus();
        }

        _lastSettingsSaveError = null;
    }

    private void ClearStatus()
    {
        StatusMessage = null;
        IsStatusError = false;
    }

    private static string ResolveApplicationVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var infoVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVersion))
        {
            var plusIndex = infoVersion.IndexOf('+');
            return plusIndex > 0 ? infoVersion[..plusIndex] : infoVersion;
        }

        return assembly.GetName().Version?.ToString(3) ?? "0.1.0";
    }
}
