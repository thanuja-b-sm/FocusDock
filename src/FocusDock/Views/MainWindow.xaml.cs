using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using FocusDock.Models;
using FocusDock.Services;
using FocusDock.ViewModels;
using Microsoft.Win32;

namespace FocusDock.Views;

public partial class MainWindow : Window
{
    private const int WmDisplayChange = 0x007E;
    private const int WmSettingChange = 0x001A;
    private const int SpiSetWorkArea = 0x002F;

    private readonly MainViewModel _viewModel;
    private readonly SettingsService _settingsService;
    private readonly AppSettings _settings;
    private readonly Action<string>? _onSettingsSaveFailed;
    private readonly DispatcherTimer _saveDebounceTimer;

    private Action? _openSettingsAction;
    private Action? _openHelpAction;
    private Action? _requestExitAction;
    private HwndSource? _hwndSource;
    private bool _hasInitialized;
    private bool _isApplyingBounds;
    private bool _needsScreenValidationOnRestore;
    private bool _screenCheckPending;
    private bool _canHideToTray;
    private bool _allowClose;
    private string? _lastSettingsSaveError;

    public MainWindow(
        MainViewModel viewModel,
        SettingsService settingsService,
        AppSettings settings,
        Action<string>? onSettingsSaveFailed = null)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _settingsService = settingsService;
        _settings = settings;
        _onSettingsSaveFailed = onSettingsSaveFailed;
        _settings.Normalize();

        _saveDebounceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(400)
        };
        _saveDebounceTimer.Tick += SaveDebounceTimer_Tick;

        Width = _settings.Window.Width;
        Height = _settings.Window.Height;
        ApplyAlwaysOnTop(_settings.Window.AlwaysOnTop, persist: false);

        DataContext = viewModel;
        _viewModel.ErrorOccurred += HandleViewModelError;

        Loaded += MainWindow_Loaded;
        LocationChanged += MainWindow_GeometryChanged;
        SizeChanged += MainWindow_GeometryChanged;
        StateChanged += MainWindow_StateChanged;
        Closing += MainWindow_Closing;
        Closed += MainWindow_Closed;
    }

    public void ConfigureLifecycleCallbacks(
        bool canHideToTray,
        Action? openSettingsAction = null,
        Action? openHelpAction = null,
        Action? requestExitAction = null)
    {
        _canHideToTray = canHideToTray;
        _openSettingsAction = openSettingsAction;
        _openHelpAction = openHelpAction;
        _requestExitAction = requestExitAction;
    }

    public void PrepareForExplicitExit()
    {
        _allowClose = true;
    }

    public void ApplyWindowPreferences()
    {
        ApplyAlwaysOnTop(_settings.Window.AlwaysOnTop, persist: false);

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            WindowPlacementHelper.ApplyWindowOpacity(hwnd, _settings.Window.Opacity);
        }
    }

    public void ResetToDefaultPosition()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        _isApplyingBounds = true;
        try
        {
            var defaultSettings = new WindowSettings
            {
                Width = WindowSettings.DefaultWidth,
                Height = WindowSettings.DefaultHeight
            };
            var defaultBounds = WindowPlacementHelper.ComputeInitialBounds(defaultSettings);
            WindowPlacementHelper.ApplyBounds(hwnd, defaultBounds);
        }
        finally
        {
            _isApplyingBounds = false;
        }

        if (CaptureCurrentNormalBounds(forcePositionUpdate: true))
        {
            ScheduleSettingsSave();
        }
    }

    public void RestoreFromTray()
    {
        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        if (_needsScreenValidationOnRestore)
        {
            _needsScreenValidationOnRestore = false;
            EnsureWindowAccessible();
        }

        BringWindowToForeground();
    }

    public void RestoreForQuickAdd()
    {
        RestoreFromTray();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            QuickTaskTextBox.Focus();
            Keyboard.Focus(QuickTaskTextBox);
            QuickTaskTextBox.CaretIndex = QuickTaskTextBox.Text.Length;
        });
    }

    public void BringTaskIntoView(Guid taskId)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            var matchingCard = _viewModel.VisibleTasks.FirstOrDefault(card => card.Item.Id == taskId);
            if (matchingCard is null)
            {
                return;
            }

            if (TasksItemsControl.ItemContainerGenerator.ContainerFromItem(matchingCard) is FrameworkElement container)
            {
                container.BringIntoView();
            }
        });
    }

    private void BringWindowToForeground()
    {
        var shouldBeTopmost = _settings.Window.AlwaysOnTop;
        if (!shouldBeTopmost)
        {
            Topmost = true;
        }

        Activate();
        Focus();
        Topmost = shouldBeTopmost;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);

        _isApplyingBounds = true;
        try
        {
            var startupWindowSettings = _settings.Window.RestorePreviousPosition
                ? _settings.Window
                : new WindowSettings
                {
                    Width = _settings.Window.Width,
                    Height = _settings.Window.Height
                };

            var initialBounds = WindowPlacementHelper.ComputeInitialBounds(startupWindowSettings);
            WindowPlacementHelper.ApplyBounds(hwnd, initialBounds);
            WindowPlacementHelper.ApplyWindowOpacity(hwnd, _settings.Window.Opacity);
        }
        finally
        {
            _isApplyingBounds = false;
        }
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_hasInitialized)
        {
            return;
        }
        _hasInitialized = true;

        SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;

        var hadSavedPosition = _settings.Window.Left.HasValue && _settings.Window.Top.HasValue;
        if (_settings.Window.RememberPosition &&
            CaptureCurrentNormalBounds(forcePositionUpdate: !hadSavedPosition) &&
            !hadSavedPosition)
        {
            ScheduleSettingsSave();
        }

        try
        {
            await _viewModel.InitializeAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not load tasks",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MainWindow_GeometryChanged(object? sender, EventArgs e)
    {
        if (!_hasInitialized || _isApplyingBounds || !IsVisible || WindowState != WindowState.Normal)
        {
            return;
        }

        if (CaptureCurrentNormalBounds())
        {
            ScheduleSettingsSave();
        }
    }

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Normal && _needsScreenValidationOnRestore)
        {
            _needsScreenValidationOnRestore = false;
            ScheduleScreenAccessibilityCheck();
        }
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        _saveDebounceTimer.Stop();
        if (IsVisible && WindowState == WindowState.Normal)
        {
            CaptureCurrentNormalBounds();
        }
        SaveSettings();

        if (_allowClose)
        {
            return;
        }

        var shouldExitOnClose = string.Equals(
            _settings.Window.CloseAction,
            WindowSettings.CloseActionExitApplication,
            StringComparison.OrdinalIgnoreCase);

        if (shouldExitOnClose)
        {
            if (_requestExitAction is not null)
            {
                e.Cancel = true;
                _requestExitAction();
            }
            return;
        }

        if (_canHideToTray)
        {
            e.Cancel = true;
            Hide();
        }
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _saveDebounceTimer.Stop();
        SystemEvents.DisplaySettingsChanged -= SystemEvents_DisplaySettingsChanged;
        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmDisplayChange || (msg == WmSettingChange && wParam.ToInt32() == SpiSetWorkArea))
        {
            ScheduleScreenAccessibilityCheck();
        }

        return IntPtr.Zero;
    }

    private void SystemEvents_DisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, ScheduleScreenAccessibilityCheck);
    }

    private void ScheduleScreenAccessibilityCheck()
    {
        if (!_hasInitialized || _screenCheckPending)
        {
            return;
        }

        _screenCheckPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _screenCheckPending = false;
            EnsureWindowAccessible();
        });
    }

    private void EnsureWindowAccessible()
    {
        if (!_hasInitialized)
        {
            return;
        }

        if (!IsVisible || WindowState == WindowState.Minimized)
        {
            _needsScreenValidationOnRestore = true;
            return;
        }

        if (WindowState != WindowState.Normal)
        {
            return;
        }

        _isApplyingBounds = true;
        bool adjusted;
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            adjusted = WindowPlacementHelper.EnsureAccessibleOnScreen(hwnd, ActualWidth, ActualHeight);
        }
        finally
        {
            _isApplyingBounds = false;
        }

        if (adjusted && CaptureCurrentNormalBounds())
        {
            ScheduleSettingsSave();
        }
    }

    private bool CaptureCurrentNormalBounds(bool forcePositionUpdate = false)
    {
        if (!IsVisible || WindowState != WindowState.Normal)
        {
            return false;
        }

        var hwnd = new WindowInteropHelper(this).Handle;
        if (!WindowPlacementHelper.TryGetWindowRect(hwnd, out var rect))
        {
            return false;
        }

        var widthDip = double.IsFinite(ActualWidth) && ActualWidth >= MinWidth
            ? ActualWidth
            : Width;
        var heightDip = double.IsFinite(ActualHeight) && ActualHeight >= MinHeight
            ? ActualHeight
            : Height;

        if (!double.IsFinite(widthDip) || widthDip < MinWidth ||
            !double.IsFinite(heightDip) || heightDip < MinHeight)
        {
            return false;
        }

        var roundedWidth = Math.Round(widthDip, 2);
        var roundedHeight = Math.Round(heightDip, 2);

        var updatePosition = forcePositionUpdate || _settings.Window.RememberPosition;
        var changed = (updatePosition && (_settings.Window.Left != rect.Left || _settings.Window.Top != rect.Top)) ||
                      Math.Abs(_settings.Window.Width - roundedWidth) > 0.01 ||
                      Math.Abs(_settings.Window.Height - roundedHeight) > 0.01;

        if (updatePosition)
        {
            _settings.Window.Left = rect.Left;
            _settings.Window.Top = rect.Top;
        }

        _settings.Window.Width = roundedWidth;
        _settings.Window.Height = roundedHeight;
        return changed;
    }

    private void ScheduleSettingsSave()
    {
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void SaveDebounceTimer_Tick(object? sender, EventArgs e)
    {
        _saveDebounceTimer.Stop();
        SaveSettings();
    }

    private void SaveSettings()
    {
        var error = _settingsService.Save(_settings);
        if (string.IsNullOrWhiteSpace(error))
        {
            _lastSettingsSaveError = null;
            return;
        }

        if (!string.Equals(error, _lastSettingsSaveError, StringComparison.Ordinal))
        {
            _lastSettingsSaveError = error;
            if (_onSettingsSaveFailed is not null)
            {
                _onSettingsSaveFailed(error);
            }
            else
            {
                MessageBox.Show(this, error, "Settings could not be saved",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void PinToggleButton_Click(object sender, RoutedEventArgs e)
    {
        var isPinned = PinToggleButton.IsChecked == true;
        ApplyAlwaysOnTop(isPinned, persist: true);
    }

    private void ApplyAlwaysOnTop(bool isPinned, bool persist)
    {
        Topmost = isPinned;
        PinToggleButton.IsChecked = isPinned;
        PinToggleButton.ToolTip = isPinned
            ? "Always on top enabled (click to unpin)"
            : "Pin window on top";
        _settings.Window.AlwaysOnTop = isPinned;

        if (persist)
        {
            _saveDebounceTimer.Stop();
            SaveSettings();
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => _openSettingsAction?.Invoke();

    private void Help_Click(object sender, RoutedEventArgs e) => _openHelpAction?.Invoke();

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private async void NewTask_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new TaskEditorWindow(taskDefaults: _settings.TaskDefaults) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.CreatedTask is not null)
        {
            try
            {
                await _viewModel.AddTaskAsync(dialog.CreatedTask);
            }
            catch (Exception ex)
            {
                HandleViewModelError(ex.Message);
            }
        }
    }

    private async void EditTask_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not TaskCardViewModel card)
        {
            return;
        }

        var dialog = new TaskEditorWindow(card.Item, _settings.TaskDefaults) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.CreatedTask is not null)
        {
            try
            {
                await _viewModel.UpdateTaskAsync(dialog.CreatedTask);
            }
            catch (Exception ex)
            {
                HandleViewModelError(ex.Message);
            }
        }
    }

    private void QuickTaskTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.AddQuickTaskCommand.CanExecute(null))
        {
            _viewModel.AddQuickTaskCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void HandleViewModelError(string message)
    {
        MessageBox.Show(this, message, "FocusDock", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
