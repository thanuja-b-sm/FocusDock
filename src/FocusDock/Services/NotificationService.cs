using System.Globalization;
using System.Windows.Threading;
using FocusDock.Models;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace FocusDock.Services;

public sealed class NotificationService : IAsyncDisposable, IDisposable
{
    public const string NotificationGroup = "FocusDockReminders";
    public const string ActionKey = "action";
    public const string EventIdKey = "eventId";

    public const string ActionOpen = "open";
    public const string ActionComplete = "complete";
    public const string ActionSnooze10 = "snooze10";
    public const string ActionSnooze30 = "snooze30";

    private static readonly TimeSpan CatchUpInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ActivationDedupWindow = TimeSpan.FromSeconds(3);

    private readonly ReminderService _reminderService;
    private readonly TaskService _taskService;
    private readonly ReminderDiagnosticLogger _logger;
    private readonly Dispatcher _uiDispatcher;
    private readonly NotificationPreferencesSettings _preferences;
    private readonly Action<TaskItem>? _onTaskUpdatedInUi;
    private readonly Action<TaskItem?>? _onOpenTaskInUi;
    private readonly Action<string>? _onNotificationsDisabledWarning;

    private readonly SemaphoreSlim _processLock = new(1, 1);
    private readonly Lock _activationDedupLock = new();
    private readonly Dictionary<string, DateTimeOffset> _recentActivations = new(StringComparer.Ordinal);

    private CancellationTokenSource? _catchUpCts;
    private Task? _catchUpTask;
    private bool _isRegistered;
    private bool _isStarted;
    private bool _warnedDisabled;
    private bool? _lastAppNotificationsEnabled;
    private AppNotificationSetting? _lastLoggedSetting;
    private bool _disposed;

    public bool IsRegistered => _isRegistered;

    public NotificationService(
        ReminderService reminderService,
        TaskService taskService,
        ReminderDiagnosticLogger logger,
        Dispatcher uiDispatcher,
        NotificationPreferencesSettings? preferences = null,
        Action<TaskItem>? onTaskUpdatedInUi = null,
        Action<TaskItem?>? onOpenTaskInUi = null,
        Action<string>? onNotificationsDisabledWarning = null)
    {
        _reminderService = reminderService ?? throw new ArgumentNullException(nameof(reminderService));
        _taskService = taskService ?? throw new ArgumentNullException(nameof(taskService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _uiDispatcher = uiDispatcher ?? throw new ArgumentNullException(nameof(uiDispatcher));
        _preferences = preferences ?? new NotificationPreferencesSettings();
        _onTaskUpdatedInUi = onTaskUpdatedInUi;
        _onOpenTaskInUi = onOpenTaskInUi;
        _onNotificationsDisabledWarning = onNotificationsDisabledWarning;
    }

    public static NotificationActivationPayload? TryGetColdStartActivation()
    {
        try
        {
            var activationArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
            if (activationArgs.Kind == ExtendedActivationKind.AppNotification &&
                activationArgs.Data is AppNotificationActivatedEventArgs notificationArgs)
            {
                var arguments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var pair in notificationArgs.Arguments)
                {
                    arguments[pair.Key] = pair.Value;
                }

                return new NotificationActivationPayload(notificationArgs.Argument, arguments);
            }
        }
        catch
        {
            // Ignore when AppInstance activation metadata is unavailable.
        }

        return null;
    }

    public static bool IsBackgroundOnlyAction(NotificationActivationPayload payload)
    {
        var action = GetAction(payload);
        return string.Equals(action, ActionComplete, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(action, ActionSnooze10, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(action, ActionSnooze30, StringComparison.OrdinalIgnoreCase);
    }

    public bool TryRegister()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_isRegistered)
        {
            return true;
        }

        var subscribed = false;
        try
        {
            // Subscribe to NotificationInvoked before Register() per Windows App SDK requirements.
            AppNotificationManager.Default.NotificationInvoked += OnNotificationInvoked;
            subscribed = true;

            AppNotificationManager.Default.Register();
            _isRegistered = true;

            var setting = AppNotificationManager.Default.Setting;
            _logger.Log("Notifications", $"AppNotificationManager registered (Setting={setting}).");
            return true;
        }
        catch (Exception ex)
        {
            if (subscribed)
            {
                try
                {
                    AppNotificationManager.Default.NotificationInvoked -= OnNotificationInvoked;
                }
                catch
                {
                    // Ignore unsubscribe errors after failed registration.
                }
            }

            _isRegistered = false;
            _logger.Log("NotificationError", $"AppNotificationManager registration failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    public void StartProcessing()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_isStarted)
        {
            return;
        }
        _isStarted = true;

        _reminderService.ReminderEventGenerated += ReminderService_ReminderEventGenerated;
        _catchUpCts = new CancellationTokenSource();
        _catchUpTask = Task.Run(() => RunCatchUpLoopAsync(_catchUpCts.Token));
    }

    public Task ProcessPendingEventsAsync(CancellationToken cancellationToken = default) =>
        ProcessPendingEventsCoreAsync(cancellationToken);

    public void NotifyPreferencesUpdated()
    {
        if (_disposed || !_isStarted || _catchUpCts is null || !_preferences.NotificationsEnabled)
        {
            return;
        }

        var token = _catchUpCts.Token;
        _ = Task.Run(() => ProcessPendingEventsCoreAsync(token), CancellationToken.None);
    }

    public async Task HandleActivationAsync(
        NotificationActivationPayload payload,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var action = GetAction(payload);
        var eventId = GetEventId(payload);

        if (ShouldSkipDuplicateActivation(action, eventId))
        {
            return;
        }

        if (eventId != Guid.Empty)
        {
            await TryRemoveNotificationAsync(eventId);
        }

        try
        {
            ReminderEvent? reminderEvent = null;
            TaskItem? task = null;

            if (eventId != Guid.Empty)
            {
                reminderEvent = await _reminderService.GetEventByIdAsync(eventId, cancellationToken);
                if (reminderEvent is not null)
                {
                    task = await _reminderService.GetTaskForEventAsync(reminderEvent.TaskId, cancellationToken);
                }
            }

            if (string.Equals(action, ActionComplete, StringComparison.OrdinalIgnoreCase))
            {
                await HandleMarkCompleteAsync(eventId, task, cancellationToken);
            }
            else if (string.Equals(action, ActionSnooze10, StringComparison.OrdinalIgnoreCase))
            {
                await HandleSnoozeAsync(eventId, task, ReminderService.Snooze10Minutes, cancellationToken);
            }
            else if (string.Equals(action, ActionSnooze30, StringComparison.OrdinalIgnoreCase))
            {
                await HandleSnoozeAsync(eventId, task, ReminderService.Snooze30Minutes, cancellationToken);
            }
            else
            {
                _onOpenTaskInUi?.Invoke(task);
            }
        }
        catch (Exception ex)
        {
            _logger.Log(
                "NotificationError",
                $"Failed processing notification action '{action}' (Event={eventId:D}): {ex.GetType().Name}: {ex.Message}");
        }
    }

    public async Task StopAsync()
    {
        if (_isStarted)
        {
            _isStarted = false;
            _reminderService.ReminderEventGenerated -= ReminderService_ReminderEventGenerated;

            if (_catchUpCts is not null)
            {
                try
                {
                    await _catchUpCts.CancelAsync();
                }
                catch
                {
                    // Ignore cancellation errors during shutdown.
                }
            }

            if (_catchUpTask is not null)
            {
                try
                {
                    await _catchUpTask.WaitAsync(TimeSpan.FromSeconds(3));
                }
                catch
                {
                    // Ignore background wait exceptions during shutdown.
                }
                _catchUpTask = null;
            }

            _catchUpCts?.Dispose();
            _catchUpCts = null;
        }

        UnregisterNotificationManager();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        await StopAsync();
        _processLock.Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        if (_isStarted)
        {
            _isStarted = false;
            _reminderService.ReminderEventGenerated -= ReminderService_ReminderEventGenerated;

            if (_catchUpCts is not null)
            {
                try
                {
                    _catchUpCts.Cancel();
                }
                catch
                {
                    // Ignore cancellation errors during synchronous disposal.
                }
            }

            if (_catchUpTask is not null)
            {
                try
                {
                    _catchUpTask.Wait(TimeSpan.FromSeconds(2));
                }
                catch
                {
                    // Ignore background wait exceptions during synchronous disposal.
                }
                _catchUpTask = null;
            }

            _catchUpCts?.Dispose();
            _catchUpCts = null;
        }

        UnregisterNotificationManager();
        _processLock.Dispose();
    }

    private void UnregisterNotificationManager()
    {
        if (!_isRegistered)
        {
            return;
        }
        _isRegistered = false;

        try
        {
            AppNotificationManager.Default.NotificationInvoked -= OnNotificationInvoked;
            AppNotificationManager.Default.Unregister();
            _logger.Log("Notifications", "AppNotificationManager unregistered.");
        }
        catch (Exception ex)
        {
            _logger.Log("NotificationError", $"AppNotificationManager unregistration failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void OnNotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        var arguments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in args.Arguments)
        {
            arguments[pair.Key] = pair.Value;
        }

        var payload = new NotificationActivationPayload(args.Argument, arguments);
        _uiDispatcher.BeginInvoke(() => _ = HandleActivationAsync(payload));
    }

    private void ReminderService_ReminderEventGenerated(object? sender, ReminderEvent e)
    {
        if (_disposed || !_isStarted || _catchUpCts is null)
        {
            return;
        }

        var token = _catchUpCts.Token;
        _ = Task.Run(() => ProcessPendingEventsCoreAsync(token), CancellationToken.None);
    }

    private async Task RunCatchUpLoopAsync(CancellationToken cancellationToken)
    {
        await ProcessPendingEventsCoreAsync(cancellationToken);

        using var timer = new PeriodicTimer(CatchUpInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await ProcessPendingEventsCoreAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown cancellation.
        }
    }

    private async Task ProcessPendingEventsCoreAsync(CancellationToken cancellationToken)
    {
        if (_disposed || !_isRegistered)
        {
            return;
        }

        var lockAcquired = false;
        try
        {
            await _processLock.WaitAsync(cancellationToken);
            lockAcquired = true;

            if (!_preferences.NotificationsEnabled)
            {
                if (_lastAppNotificationsEnabled != false)
                {
                    _lastAppNotificationsEnabled = false;
                    _logger.Log("NotificationSetting", "FocusDock notifications disabled in Settings. Pending events remain queued.");
                }
                return;
            }

            if (_lastAppNotificationsEnabled == false)
            {
                _lastAppNotificationsEnabled = true;
                _logger.Log("NotificationSetting", "FocusDock notifications re-enabled in Settings.");
            }
            else
            {
                _lastAppNotificationsEnabled ??= true;
            }

            var setting = AppNotificationManager.Default.Setting;
            if (setting != AppNotificationSetting.Enabled)
            {
                if (_lastLoggedSetting != setting)
                {
                    _lastLoggedSetting = setting;
                    _logger.Log(
                        "NotificationSetting",
                        $"Windows notifications unavailable (Setting={setting}). Pending events remain queued.");

                    if (!_warnedDisabled)
                    {
                        _warnedDisabled = true;
                        _onNotificationsDisabledWarning?.Invoke(
                            "FocusDock notifications are disabled in Windows Settings. Reminder events will remain pending until re-enabled.");
                    }
                }
                return;
            }

            if (_lastLoggedSetting is not null && _lastLoggedSetting != AppNotificationSetting.Enabled)
            {
                _lastLoggedSetting = AppNotificationSetting.Enabled;
                _logger.Log("NotificationSetting", "Windows notifications re-enabled; delivering pending events.");
            }
            else
            {
                _lastLoggedSetting ??= AppNotificationSetting.Enabled;
            }

            var pendingEvents = await _reminderService.GetPendingEventsAsync(cancellationToken);
            foreach (var pendingEvent in pendingEvents)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await TryDeliverEventAsync(pendingEvent, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown cancellation.
        }
        catch (Exception ex)
        {
            _logger.Log("NotificationError", $"Pending notification processing failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            if (lockAcquired)
            {
                _processLock.Release();
            }
        }
    }

    private async Task TryDeliverEventAsync(ReminderEvent candidateEvent, CancellationToken cancellationToken)
    {
        var latestEvent = await _reminderService.GetEventByIdAsync(candidateEvent.Id, cancellationToken);
        if (latestEvent is null || latestEvent.Status != ReminderEventStatus.Pending)
        {
            return;
        }

        var task = await _reminderService.GetTaskForEventAsync(latestEvent.TaskId, cancellationToken);
        if (task is null || task.IsCompleted)
        {
            await _reminderService.CancelPendingEventsForTaskAsync(latestEvent.TaskId, cancellationToken);
            return;
        }

        if (!IsEventValidForTask(latestEvent, task))
        {
            await _reminderService.CancelEventByIdAsync(latestEvent.Id, cancellationToken);
            return;
        }

        try
        {
            var notification = BuildNotification(latestEvent, task, _preferences.SoundEnabled);
            AppNotificationManager.Default.Show(notification);

            await _reminderService.MarkEventDeliveredAsync(latestEvent.Id, cancellationToken);
            _logger.Log(
                "NotificationShown",
                $"Event={latestEvent.Id:D} Type={latestEvent.EventType} Task={task.Id:D}");
        }
        catch (Exception ex)
        {
            _logger.Log(
                "NotificationError",
                $"Failed showing notification Event={latestEvent.Id:D} Task={task.Id:D}: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private async Task HandleMarkCompleteAsync(Guid eventId, TaskItem? task, CancellationToken cancellationToken)
    {
        if (task is null)
        {
            _logger.Log("NotificationAction", $"Ignored complete action for missing task (Event={eventId:D}).");
            return;
        }

        if (task.IsCompleted)
        {
            _logger.Log("NotificationAction", $"Task={task.Id:D} already completed (Event={eventId:D}).");
            _onTaskUpdatedInUi?.Invoke(task);
            return;
        }

        task.IsCompleted = true;
        task.CompletedAtUtc = DateTimeOffset.UtcNow;
        await _taskService.UpdateAsync(task, cancellationToken);
        _onTaskUpdatedInUi?.Invoke(task);

        _logger.Log("NotificationAction", $"Completed Task={task.Id:D} via Event={eventId:D}");
    }

    private async Task HandleSnoozeAsync(
        Guid eventId,
        TaskItem? task,
        TimeSpan duration,
        CancellationToken cancellationToken)
    {
        if (task is null || task.IsCompleted)
        {
            _logger.Log("NotificationAction", $"Ignored snooze action for inactive/missing task (Event={eventId:D}).");
            return;
        }

        await _reminderService.SnoozeTaskAsync(task.Id, duration, cancellationToken);
        var refreshed = await _taskService.GetByIdAsync(task.Id, cancellationToken);
        if (refreshed is not null)
        {
            _onTaskUpdatedInUi?.Invoke(refreshed);
        }

        _logger.Log(
            "NotificationAction",
            $"Snoozed Task={task.Id:D} DurationMinutes={duration.TotalMinutes:0} via Event={eventId:D}");
    }

    private async Task TryRemoveNotificationAsync(Guid eventId)
    {
        if (!_isRegistered)
        {
            return;
        }

        try
        {
            await AppNotificationManager.Default.RemoveByTagAndGroupAsync(
                eventId.ToString("D"),
                NotificationGroup);
        }
        catch (Exception ex)
        {
            _logger.Log(
                "NotificationError",
                $"Failed removing notification tag {eventId:D}: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private bool ShouldSkipDuplicateActivation(string action, Guid eventId)
    {
        var key = $"{action.ToLowerInvariant()}:{eventId:D}";
        var now = DateTimeOffset.UtcNow;

        lock (_activationDedupLock)
        {
            var expiredKeys = _recentActivations
                .Where(entry => now - entry.Value > ActivationDedupWindow)
                .Select(entry => entry.Key)
                .ToList();

            foreach (var expired in expiredKeys)
            {
                _recentActivations.Remove(expired);
            }

            if (_recentActivations.TryGetValue(key, out var previous) &&
                now - previous <= ActivationDedupWindow)
            {
                return true;
            }

            _recentActivations[key] = now;
            return false;
        }
    }

    private static AppNotification BuildNotification(ReminderEvent reminderEvent, TaskItem task, bool soundEnabled)
    {
        var eventIdString = reminderEvent.Id.ToString("D");

        var (title, supportingText) = reminderEvent.EventType switch
        {
            ReminderEventType.UpcomingDeadline => (
                "Upcoming deadline",
                FormatUpcomingDueText(task.DueAtUtc)),
            ReminderEventType.DeadlineReached => (
                "Deadline reached",
                "Your task deadline has arrived."),
            ReminderEventType.SnoozedReminder => (
                "Task reminder",
                "Your snoozed reminder is due."),
            _ => (
                "Task reminder",
                "FocusDock reminder.")
        };

        var completeButton = new AppNotificationButton("Mark complete")
            .AddArgument(ActionKey, ActionComplete)
            .AddArgument(EventIdKey, eventIdString);

        var snooze10Button = new AppNotificationButton("Snooze 10 min")
            .AddArgument(ActionKey, ActionSnooze10)
            .AddArgument(EventIdKey, eventIdString);

        var snooze30Button = new AppNotificationButton("Snooze 30 min")
            .AddArgument(ActionKey, ActionSnooze30)
            .AddArgument(EventIdKey, eventIdString);

        var builder = new AppNotificationBuilder()
            .AddArgument(ActionKey, ActionOpen)
            .AddArgument(EventIdKey, eventIdString)
            .SetTag(eventIdString)
            .SetGroup(NotificationGroup)
            .AddText(title)
            .AddText(task.Title)
            .AddText(supportingText)
            .AddButton(completeButton)
            .AddButton(snooze10Button)
            .AddButton(snooze30Button);

        if (!soundEnabled)
        {
            builder.MuteAudio();
        }

        return builder.BuildNotification();
    }

    private static string FormatUpcomingDueText(DateTimeOffset? dueAtUtc)
    {
        if (!dueAtUtc.HasValue)
        {
            return "Deadline approaching.";
        }

        var localDue = dueAtUtc.Value.ToLocalTime();
        return $"Due {localDue.ToString("MMMM d 'at' h:mm tt", CultureInfo.CurrentCulture)}.";
    }

    private static bool IsEventValidForTask(ReminderEvent reminderEvent, TaskItem task)
    {
        var expectedVersionToken = $":v{Math.Max(1, task.ReminderScheduleVersion)}:";
        if (!reminderEvent.DeduplicationKey.Contains(expectedVersionToken, StringComparison.Ordinal))
        {
            return false;
        }

        return reminderEvent.EventType switch
        {
            ReminderEventType.UpcomingDeadline =>
                task.DueAtUtc.HasValue && task.ReminderMinutesBefore is > 0,
            ReminderEventType.DeadlineReached =>
                task.DueAtUtc.HasValue && task.ReminderMinutesBefore.HasValue,
            ReminderEventType.SnoozedReminder => true,
            _ => false
        };
    }

    private static string GetAction(NotificationActivationPayload payload)
    {
        if (payload.Arguments.TryGetValue(ActionKey, out var action) &&
            !string.IsNullOrWhiteSpace(action))
        {
            return action.Trim();
        }

        return ActionOpen;
    }

    private static Guid GetEventId(NotificationActivationPayload payload)
    {
        if (payload.Arguments.TryGetValue(EventIdKey, out var rawId) &&
            Guid.TryParse(rawId, out var eventId))
        {
            return eventId;
        }

        return Guid.Empty;
    }
}
