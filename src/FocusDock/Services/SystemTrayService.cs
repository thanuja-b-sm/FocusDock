using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace FocusDock.Services;

public sealed class SystemTrayService : IDisposable
{
    private readonly Action _openDashboard;
    private readonly Action _quickAddTask;
    private readonly Action _showTodayTasks;
    private readonly Action _openSettings;
    private readonly Action _openHelp;
    private readonly Action _exitApplication;
    private readonly Func<bool> _getStartWithWindowsState;
    private readonly Func<bool> _getShowDashboardOnStartupState;
    private readonly Func<bool, bool> _setStartWithWindows;
    private readonly Func<bool, bool> _setShowDashboardOnStartup;

    private Forms.NotifyIcon? _notifyIcon;
    private Forms.ContextMenuStrip? _contextMenu;
    private Forms.ToolStripMenuItem? _quickAddItem;
    private Forms.ToolStripMenuItem? _startWithWindowsItem;
    private Forms.ToolStripMenuItem? _showDashboardOnStartupItem;
    private Drawing.Icon? _trayIcon;
    private Drawing.Font? _boldMenuFont;
    private bool _isGlobalShortcutAvailable = true;
    private string _shortcutDisplay = GlobalHotkeyService.DefaultShortcutDisplay;
    private string? _shortcutUnavailableReason;
    private bool _initialized;
    private bool _disposed;

    public SystemTrayService(
        Action openDashboard,
        Action quickAddTask,
        Action showTodayTasks,
        Action openSettings,
        Action openHelp,
        Action exitApplication,
        Func<bool> getStartWithWindowsState,
        Func<bool> getShowDashboardOnStartupState,
        Func<bool, bool> setStartWithWindows,
        Func<bool, bool> setShowDashboardOnStartup)
    {
        _openDashboard = openDashboard ?? throw new ArgumentNullException(nameof(openDashboard));
        _quickAddTask = quickAddTask ?? throw new ArgumentNullException(nameof(quickAddTask));
        _showTodayTasks = showTodayTasks ?? throw new ArgumentNullException(nameof(showTodayTasks));
        _openSettings = openSettings ?? throw new ArgumentNullException(nameof(openSettings));
        _openHelp = openHelp ?? throw new ArgumentNullException(nameof(openHelp));
        _exitApplication = exitApplication ?? throw new ArgumentNullException(nameof(exitApplication));
        _getStartWithWindowsState = getStartWithWindowsState ?? throw new ArgumentNullException(nameof(getStartWithWindowsState));
        _getShowDashboardOnStartupState = getShowDashboardOnStartupState ?? throw new ArgumentNullException(nameof(getShowDashboardOnStartupState));
        _setStartWithWindows = setStartWithWindows ?? throw new ArgumentNullException(nameof(setStartWithWindows));
        _setShowDashboardOnStartup = setShowDashboardOnStartup ?? throw new ArgumentNullException(nameof(setShowDashboardOnStartup));
    }

    public void Initialize()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_initialized)
        {
            return;
        }

        Drawing.Icon? icon = null;
        Forms.ContextMenuStrip? menu = null;
        Forms.NotifyIcon? notifyIcon = null;

        try
        {
            icon = CreateBrandedIcon();
            menu = BuildContextMenu();
            notifyIcon = new Forms.NotifyIcon
            {
                Icon = icon,
                Text = "FocusDock",
                ContextMenuStrip = menu,
                Visible = true
            };
            notifyIcon.MouseDoubleClick += NotifyIcon_MouseDoubleClick;

            _trayIcon = icon;
            _contextMenu = menu;
            _notifyIcon = notifyIcon;
            _initialized = true;
        }
        catch
        {
            if (notifyIcon is not null)
            {
                notifyIcon.MouseDoubleClick -= NotifyIcon_MouseDoubleClick;
                notifyIcon.Visible = false;
                notifyIcon.Dispose();
            }

            menu?.Dispose();
            _boldMenuFont?.Dispose();
            _boldMenuFont = null;
            icon?.Dispose();
            throw;
        }
    }

    public void SetGlobalShortcutAvailability(
        bool isAvailable,
        string? shortcutDisplay = null,
        string? unavailableReason = null)
    {
        _isGlobalShortcutAvailable = isAvailable;
        _shortcutDisplay = string.IsNullOrWhiteSpace(shortcutDisplay)
            ? GlobalHotkeyService.DefaultShortcutDisplay
            : shortcutDisplay;
        _shortcutUnavailableReason = unavailableReason;
        ApplyQuickAddMenuLabel();
    }

    public void ShowWarningBalloon(string title, string message)
    {
        if (_disposed || !_initialized || _notifyIcon is null)
        {
            return;
        }

        _notifyIcon.ShowBalloonTip(5000, title, message, Forms.ToolTipIcon.Warning);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _initialized = false;

        if (_notifyIcon is not null)
        {
            _notifyIcon.MouseDoubleClick -= NotifyIcon_MouseDoubleClick;
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }

        _contextMenu?.Dispose();
        _contextMenu = null;
        _quickAddItem = null;
        _startWithWindowsItem = null;
        _showDashboardOnStartupItem = null;

        _boldMenuFont?.Dispose();
        _boldMenuFont = null;

        _trayIcon?.Dispose();
        _trayIcon = null;
    }

    private Forms.ContextMenuStrip BuildContextMenu()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Opening += (_, _) => RefreshStartupMenuStates();

        var openItem = new Forms.ToolStripMenuItem("Open Dashboard", null, (_, _) => _openDashboard());
        _boldMenuFont = new Drawing.Font(openItem.Font, Drawing.FontStyle.Bold);
        openItem.Font = _boldMenuFont;

        _quickAddItem = new Forms.ToolStripMenuItem("Quick Add Task", null, (_, _) => _quickAddTask());
        ApplyQuickAddMenuLabel();
        var todayItem = new Forms.ToolStripMenuItem("Today's Tasks", null, (_, _) => _showTodayTasks());

        var startupMenu = new Forms.ToolStripMenuItem("Startup");
        _startWithWindowsItem = new Forms.ToolStripMenuItem("Start with Windows")
        {
            Checked = _getStartWithWindowsState()
        };
        _startWithWindowsItem.Click += (_, _) =>
        {
            var desired = !_startWithWindowsItem.Checked;
            _startWithWindowsItem.Checked = _setStartWithWindows(desired);
        };

        _showDashboardOnStartupItem = new Forms.ToolStripMenuItem("Show dashboard on startup")
        {
            Checked = _getShowDashboardOnStartupState()
        };
        _showDashboardOnStartupItem.Click += (_, _) =>
        {
            var desired = !_showDashboardOnStartupItem.Checked;
            _showDashboardOnStartupItem.Checked = _setShowDashboardOnStartup(desired);
        };

        startupMenu.DropDownItems.Add(_startWithWindowsItem);
        startupMenu.DropDownItems.Add(_showDashboardOnStartupItem);

        var settingsItem = new Forms.ToolStripMenuItem("Settings", null, (_, _) => _openSettings());
        var helpItem = new Forms.ToolStripMenuItem("Help & Getting Started", null, (_, _) => _openHelp());
        var exitItem = new Forms.ToolStripMenuItem("Exit FocusDock", null, (_, _) => _exitApplication());

        menu.Items.Add(openItem);
        menu.Items.Add(_quickAddItem);
        menu.Items.Add(todayItem);
        menu.Items.Add(startupMenu);
        menu.Items.Add(settingsItem);
        menu.Items.Add(helpItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        return menu;
    }

    private void ApplyQuickAddMenuLabel()
    {
        if (_quickAddItem is null)
        {
            return;
        }

        if (_isGlobalShortcutAvailable)
        {
            _quickAddItem.Text = $"Quick Add Task ({_shortcutDisplay})";
            _quickAddItem.ToolTipText = "Open Quick Capture";
        }
        else
        {
            _quickAddItem.Text = "Quick Add Task (Shortcut unavailable)";
            _quickAddItem.ToolTipText = _shortcutUnavailableReason
                ?? $"Global shortcut {_shortcutDisplay} is unavailable.";
        }
    }

    private void RefreshStartupMenuStates()
    {
        if (_startWithWindowsItem is not null)
        {
            _startWithWindowsItem.Checked = _getStartWithWindowsState();
        }

        if (_showDashboardOnStartupItem is not null)
        {
            _showDashboardOnStartupItem.Checked = _getShowDashboardOnStartupState();
        }
    }

    private void NotifyIcon_MouseDoubleClick(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button == Forms.MouseButtons.Left)
        {
            _openDashboard();
        }
    }

    private static Drawing.Icon CreateBrandedIcon()
    {
        const int size = 32;
        using var bitmap = new Drawing.Bitmap(size, size, Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = Drawing.Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            graphics.Clear(Drawing.Color.Transparent);

            var rect = new Drawing.RectangleF(1f, 1f, size - 2f, size - 2f);
            using var path = CreateRoundedRectangle(rect, 9f);
            using var accentBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(0x78, 0x95, 0xFF));
            graphics.FillPath(accentBrush, path);

            using var font = new Drawing.Font("Segoe UI", 18f, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel);
            using var format = new Drawing.StringFormat
            {
                Alignment = Drawing.StringAlignment.Center,
                LineAlignment = Drawing.StringAlignment.Center
            };
            graphics.DrawString("F", font, Drawing.Brushes.White, new Drawing.RectangleF(0f, 0.5f, size, size), format);
        }

        var hIcon = bitmap.GetHicon();
        try
        {
            using var transientIcon = Drawing.Icon.FromHandle(hIcon);
            return (Drawing.Icon)transientIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath CreateRoundedRectangle(Drawing.RectangleF bounds, float radius)
    {
        var diameter = radius * 2f;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
