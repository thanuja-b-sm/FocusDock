namespace FocusDock.Models;

public sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public WindowSettings Window { get; set; } = new();
    public StartupSettings Startup { get; set; } = new();
    public AppearanceSettings Appearance { get; set; } = new();
    public TaskDefaultsSettings TaskDefaults { get; set; } = new();
    public ShortcutSettings Shortcut { get; set; } = new();
    public NotificationPreferencesSettings Notifications { get; set; } = new();

    public void Normalize()
    {
        Window ??= new WindowSettings();
        Window.Normalize();

        Startup ??= new StartupSettings();

        Appearance ??= new AppearanceSettings();
        Appearance.Normalize();

        TaskDefaults ??= new TaskDefaultsSettings();
        TaskDefaults.Normalize();

        Shortcut ??= new ShortcutSettings();
        Shortcut.Normalize();

        Notifications ??= new NotificationPreferencesSettings();
    }
}

public sealed class StartupSettings
{
    public bool ShowDashboardOnStartup { get; set; } = true;
}

public sealed class WindowSettings
{
    public const double DefaultWidth = 420;
    public const double DefaultHeight = 820;
    public const double MinWidth = 390;
    public const double MinHeight = 620;
    public const double MinOpacity = 0.75;
    public const double MaxOpacity = 1.0;

    public const string CloseActionMinimizeToTray = "MinimizeToTray";
    public const string CloseActionExitApplication = "ExitApplication";

    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Width { get; set; } = DefaultWidth;
    public double Height { get; set; } = DefaultHeight;
    public bool AlwaysOnTop { get; set; }
    public bool RememberPosition { get; set; } = true;
    public bool RestorePreviousPosition { get; set; } = true;
    public string CloseAction { get; set; } = CloseActionMinimizeToTray;
    public double Opacity { get; set; } = MaxOpacity;

    public void Normalize()
    {
        if (Left.HasValue && !double.IsFinite(Left.Value))
        {
            Left = null;
        }

        if (Top.HasValue && !double.IsFinite(Top.Value))
        {
            Top = null;
        }

        if (!Left.HasValue || !Top.HasValue)
        {
            Left = null;
            Top = null;
        }

        Width = double.IsFinite(Width) && Width > 0
            ? Math.Max(MinWidth, Width)
            : DefaultWidth;

        Height = double.IsFinite(Height) && Height > 0
            ? Math.Max(MinHeight, Height)
            : DefaultHeight;

        CloseAction = string.Equals(CloseAction, CloseActionExitApplication, StringComparison.OrdinalIgnoreCase)
            ? CloseActionExitApplication
            : CloseActionMinimizeToTray;

        Opacity = double.IsFinite(Opacity)
            ? Math.Clamp(Opacity, MinOpacity, MaxOpacity)
            : MaxOpacity;
    }
}

public sealed class AppearanceSettings
{
    public const string ThemeDark = "Dark";
    public const string ThemeLight = "Light";

    public string Theme { get; set; } = ThemeDark;

    public void Normalize()
    {
        Theme = string.Equals(Theme, ThemeLight, StringComparison.OrdinalIgnoreCase)
            ? ThemeLight
            : ThemeDark;
    }
}

public sealed class TaskDefaultsSettings
{
    public TaskPriority DefaultPriority { get; set; } = TaskPriority.Medium;
    public int? DefaultReminderMinutesBefore { get; set; } = 30;

    public void Normalize()
    {
        if (!Enum.IsDefined(DefaultPriority))
        {
            DefaultPriority = TaskPriority.Medium;
        }

        if (DefaultReminderMinutesBefore.HasValue && DefaultReminderMinutesBefore.Value < 0)
        {
            DefaultReminderMinutesBefore = 30;
        }
    }
}

public sealed class ShortcutSettings
{
    public const uint DefaultModifiers = 0x0002 | 0x0004; // Ctrl + Shift
    public const uint DefaultVirtualKey = 0x20;           // Space
    public const string DefaultDisplayText = "Ctrl+Shift+Space";

    public uint Modifiers { get; set; } = DefaultModifiers;
    public uint VirtualKey { get; set; } = DefaultVirtualKey;
    public string DisplayText { get; set; } = DefaultDisplayText;

    public void Normalize()
    {
        if (Modifiers == 0 || VirtualKey == 0 || string.IsNullOrWhiteSpace(DisplayText))
        {
            Modifiers = DefaultModifiers;
            VirtualKey = DefaultVirtualKey;
            DisplayText = DefaultDisplayText;
        }
        else
        {
            DisplayText = DisplayText.Trim();
        }
    }
}

public sealed class NotificationPreferencesSettings
{
    public bool NotificationsEnabled { get; set; } = true;
    public bool RemindersEnabled { get; set; } = true;
    public bool SoundEnabled { get; set; } = true;
}
