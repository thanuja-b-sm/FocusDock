using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusDock.Models;
using FocusDock.Services;

namespace FocusDock.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly TaskService _taskService;
    private List<TaskItem> _allTasks = [];
    private Task? _initializationTask;

    public ObservableCollection<TaskCardViewModel> VisibleTasks { get; } = [];
    public event Action<string>? ErrorOccurred;

    [ObservableProperty]
    private string selectedFilter = "Today";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddQuickTaskCommand))]
    private string quickTaskTitle = string.Empty;

    [ObservableProperty]
    private string greeting = BuildGreeting();

    [ObservableProperty]
    private string dateLabel = DateTime.Now.ToString("dddd, MMMM d, yyyy");

    [ObservableProperty]
    private string currentSectionTitle = "Today's focus";

    [ObservableProperty]
    private string todayProgressLabel = "No deadlines today";

    [ObservableProperty]
    private double todayProgressValue;

    [ObservableProperty]
    private bool hasVisibleTasks;

    [ObservableProperty]
    private string emptyMessage = "Nothing here yet. Add a task to get started.";

    [ObservableProperty]
    private string openTaskCountLabel = "0 open tasks";

    public MainViewModel(TaskService taskService)
    {
        _taskService = taskService;
    }

    public Task InitializeAsync()
    {
        _initializationTask ??= InitializeCoreAsync();
        return _initializationTask;
    }

    private async Task InitializeCoreAsync()
    {
        try
        {
            _allTasks = (await _taskService.GetAllAsync()).ToList();
            RefreshView();
        }
        catch
        {
            _initializationTask = null;
            throw;
        }
    }

    partial void OnSelectedFilterChanged(string value) => RefreshView();

    [RelayCommand(CanExecute = nameof(CanAddQuickTask))]
    private async Task AddQuickTaskAsync()
    {
        var title = QuickTaskTitle.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            return;
        }

        try
        {
            var task = new TaskItem
            {
                Title = title,
                Priority = TaskPriority.Medium
            };
            await _taskService.AddAsync(task);
            _allTasks.Insert(0, task);
            QuickTaskTitle = string.Empty;
            SelectedFilter = "Today";
            RefreshView();
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke(ex.Message);
        }
    }

    private bool CanAddQuickTask() => !string.IsNullOrWhiteSpace(QuickTaskTitle);

    [RelayCommand]
    private void SetFilter(string? filter)
    {
        if (!string.IsNullOrWhiteSpace(filter))
        {
            SelectedFilter = filter;
        }
    }

    [RelayCommand]
    private async Task ToggleCompleteAsync(TaskCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        var task = card.Item;
        var previousState = task.IsCompleted;
        var previousCompletedAt = task.CompletedAtUtc;
        task.IsCompleted = !task.IsCompleted;
        task.CompletedAtUtc = task.IsCompleted ? DateTimeOffset.UtcNow : null;

        try
        {
            await _taskService.UpdateAsync(task);
            RefreshView();
        }
        catch (Exception ex)
        {
            task.IsCompleted = previousState;
            task.CompletedAtUtc = previousCompletedAt;
            ErrorOccurred?.Invoke(ex.Message);
            RefreshView();
        }
    }

    [RelayCommand]
    private async Task DeleteTaskAsync(TaskCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        try
        {
            await _taskService.DeleteAsync(card.Item.Id);
            _allTasks.RemoveAll(task => task.Id == card.Item.Id);
            RefreshView();
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke(ex.Message);
        }
    }

    public async Task AddTaskAsync(TaskItem task)
    {
        await _taskService.AddAsync(task);
        _allTasks.Insert(0, task);
        SelectedFilter = "Today";
        RefreshView();
    }

    public async Task UpdateTaskAsync(TaskItem task)
    {
        await _taskService.UpdateAsync(task);
        var index = _allTasks.FindIndex(existing => existing.Id == task.Id);
        if (index >= 0)
        {
            _allTasks[index] = task;
        }
        else
        {
            _allTasks.Insert(0, task);
        }
        RefreshView();
    }

    public void SyncExternalTaskUpdate(TaskItem task)
    {
        var index = _allTasks.FindIndex(existing => existing.Id == task.Id);
        if (index >= 0)
        {
            _allTasks[index] = task;
        }
        else
        {
            _allTasks.Insert(0, task);
        }
        RefreshView();
    }

    private void RefreshView()
    {
        Greeting = BuildGreeting();
        DateLabel = DateTime.Now.ToString("dddd, MMMM d, yyyy");

        var now = DateTimeOffset.Now;
        var today = DateTime.Today;

        IEnumerable<TaskItem> filtered = SelectedFilter switch
        {
            "Upcoming" => _allTasks.Where(task => !task.IsCompleted &&
                task.DueAtUtc.HasValue && task.DueAtUtc.Value.ToLocalTime().Date > today),
            "Overdue" => _allTasks.Where(task => !task.IsCompleted &&
                task.DueAtUtc.HasValue && task.DueAtUtc.Value < now),
            "All Open" => _allTasks.Where(task => !task.IsCompleted),
            "Completed" => _allTasks.Where(task => task.IsCompleted),
            _ => _allTasks.Where(task => !task.IsCompleted &&
                (!task.DueAtUtc.HasValue ||
                 (task.DueAtUtc.Value.ToLocalTime().Date == today && task.DueAtUtc.Value >= now)))
        };

        var visible = filtered
            .OrderBy(task => task.DueAtUtc ?? DateTimeOffset.MaxValue)
            .ThenByDescending(task => task.Priority)
            .ToList();

        VisibleTasks.Clear();
        foreach (var task in visible)
        {
            VisibleTasks.Add(new TaskCardViewModel(task));
        }

        HasVisibleTasks = VisibleTasks.Count > 0;
        CurrentSectionTitle = SelectedFilter switch
        {
            "Upcoming" => "Coming up",
            "Overdue" => "Needs attention",
            "All Open" => "All open tasks",
            "Completed" => "Completed tasks",
            _ => "Today's focus"
        };
        EmptyMessage = SelectedFilter switch
        {
            "Upcoming" => "No upcoming deadlines. Enjoy the breathing room.",
            "Overdue" => "You're all caught up. Nothing is overdue.",
            "All Open" => "No open tasks. You're all clear.",
            "Completed" => "Completed tasks will appear here.",
            _ => "Nothing on your list yet. Add a task to get started."
        };

        var todayTasks = _allTasks
            .Where(task => task.DueAtUtc.HasValue && task.DueAtUtc.Value.ToLocalTime().Date == today)
            .ToList();
        var completedToday = todayTasks.Count(task => task.IsCompleted);
        TodayProgressValue = todayTasks.Count == 0
            ? 0
            : completedToday * 100d / todayTasks.Count;
        TodayProgressLabel = todayTasks.Count == 0
            ? "No deadlines today"
            : $"{completedToday} of {todayTasks.Count} completed";

        var openCount = _allTasks.Count(task => !task.IsCompleted);
        OpenTaskCountLabel = openCount == 1 ? "1 open task" : $"{openCount} open tasks";
    }

    private static string BuildGreeting()
    {
        var hour = DateTime.Now.Hour;
        return hour switch
        {
            < 12 => "Good morning",
            < 17 => "Good afternoon",
            _ => "Good evening"
        };
    }
}
