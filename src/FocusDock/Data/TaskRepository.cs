using System.Globalization;
using FocusDock.Models;
using Microsoft.Data.Sqlite;

namespace FocusDock.Data;

public sealed class TaskRepository
{
    private readonly DatabaseService _database;

    public TaskRepository(DatabaseService database)
    {
        _database = database;
    }

    public async Task<IReadOnlyList<TaskItem>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var tasks = new List<TaskItem>();

        await using var connection = _database.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Title, Description, DueAtUtc, Priority, IsCompleted,
                   CreatedAtUtc, UpdatedAtUtc, CompletedAtUtc
            FROM Tasks
            ORDER BY CreatedAtUtc DESC;
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            tasks.Add(new TaskItem
            {
                Id = Guid.Parse(reader.GetString(0)),
                Title = reader.GetString(1),
                Description = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                DueAtUtc = ReadNullableDateTimeOffset(reader, 3),
                Priority = (TaskPriority)reader.GetInt32(4),
                IsCompleted = reader.GetInt32(5) == 1,
                CreatedAtUtc = ReadDateTimeOffset(reader.GetString(6)),
                UpdatedAtUtc = ReadDateTimeOffset(reader.GetString(7)),
                CompletedAtUtc = ReadNullableDateTimeOffset(reader, 8)
            });
        }

        return tasks;
    }

    public async Task InsertAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        await using var connection = _database.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Tasks (
                Id, Title, Description, DueAtUtc, Priority, IsCompleted,
                CreatedAtUtc, UpdatedAtUtc, CompletedAtUtc
            ) VALUES (
                $id, $title, $description, $dueAtUtc, $priority, $isCompleted,
                $createdAtUtc, $updatedAtUtc, $completedAtUtc
            );
            """;
        AddTaskParameters(command, task);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpdateAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        await using var connection = _database.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Tasks SET
                Title = $title,
                Description = $description,
                DueAtUtc = $dueAtUtc,
                Priority = $priority,
                IsCompleted = $isCompleted,
                CreatedAtUtc = $createdAtUtc,
                UpdatedAtUtc = $updatedAtUtc,
                CompletedAtUtc = $completedAtUtc
            WHERE Id = $id;
            """;
        AddTaskParameters(command, task);
        var rowsAffected = await command.ExecuteNonQueryAsync(cancellationToken);
        if (rowsAffected == 0)
        {
            throw new InvalidOperationException("The task no longer exists in the local database.");
        }
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = _database.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Tasks WHERE Id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void AddTaskParameters(SqliteCommand command, TaskItem task)
    {
        command.Parameters.AddWithValue("$id", task.Id.ToString("D"));
        command.Parameters.AddWithValue("$title", task.Title);
        command.Parameters.AddWithValue("$description", task.Description ?? string.Empty);
        command.Parameters.AddWithValue("$dueAtUtc", (object?)FormatNullableDateTimeOffset(task.DueAtUtc) ?? DBNull.Value);
        command.Parameters.AddWithValue("$priority", (int)task.Priority);
        command.Parameters.AddWithValue("$isCompleted", task.IsCompleted ? 1 : 0);
        command.Parameters.AddWithValue("$createdAtUtc", FormatDateTimeOffset(task.CreatedAtUtc));
        command.Parameters.AddWithValue("$updatedAtUtc", FormatDateTimeOffset(task.UpdatedAtUtc));
        command.Parameters.AddWithValue("$completedAtUtc", (object?)FormatNullableDateTimeOffset(task.CompletedAtUtc) ?? DBNull.Value);
    }

    private static string FormatDateTimeOffset(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static string? FormatNullableDateTimeOffset(DateTimeOffset? value) =>
        value.HasValue ? FormatDateTimeOffset(value.Value) : null;

    private static DateTimeOffset ReadDateTimeOffset(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static DateTimeOffset? ReadNullableDateTimeOffset(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : ReadDateTimeOffset(reader.GetString(ordinal));
}
