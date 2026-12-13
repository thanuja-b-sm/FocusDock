namespace FocusDock.Models;

public sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public WindowSettings Window { get; set; } = new();
    public StartupSettings Startup { get; set; } = new();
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

    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Width { get; set; } = DefaultWidth;
    public double Height { get; set; } = DefaultHeight;
    public bool AlwaysOnTop { get; set; }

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
    }
}
