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

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Title, Description, DueAtUtc, Priority, IsCompleted,
                   CreatedAtUtc, UpdatedAtUtc, CompletedAtUtc,
                   ReminderMinutesBefore, SnoozedUntilUtc, ReminderScheduleVersion
            FROM Tasks
            ORDER BY CreatedAtUtc DESC;
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            tasks.Add(ReadTaskItem(reader));
        }

        return tasks;
    }

    public async Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Title, Description, DueAtUtc, Priority, IsCompleted,
                   CreatedAtUtc, UpdatedAtUtc, CompletedAtUtc,
                   ReminderMinutesBefore, SnoozedUntilUtc, ReminderScheduleVersion
            FROM Tasks
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", id.ToString("D"));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadTaskItem(reader) : null;
    }

    public async Task InsertAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Tasks (
                Id, Title, Description, DueAtUtc, Priority, IsCompleted,
                CreatedAtUtc, UpdatedAtUtc, CompletedAtUtc,
                ReminderMinutesBefore, SnoozedUntilUtc, ReminderScheduleVersion
            ) VALUES (
                $id, $title, $description, $dueAtUtc, $priority, $isCompleted,
                $createdAtUtc, $updatedAtUtc, $completedAtUtc,
                $reminderMinutesBefore, $snoozedUntilUtc, $reminderScheduleVersion
            );
            """;
        AddTaskParameters(command, task);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> UpdateAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            DateTimeOffset? existingDueAtUtc;
            int? existingReminderMinutesBefore;
            bool existingIsCompleted;
            DateTimeOffset? existingSnoozedUntilUtc;
            int existingScheduleVersion;

            using (var selectCommand = connection.CreateCommand())
            {
                selectCommand.Transaction = transaction;
                selectCommand.CommandText = """
                    SELECT DueAtUtc, ReminderMinutesBefore, IsCompleted,
                           SnoozedUntilUtc, ReminderScheduleVersion
                    FROM Tasks
                    WHERE Id = $id;
                    """;
                selectCommand.Parameters.AddWithValue("$id", task.Id.ToString("D"));

                await using var reader = await selectCommand.ExecuteReaderAsync(cancellationToken);
                if (!await reader.ReadAsync(cancellationToken))
                {
                    throw new InvalidOperationException("The task no longer exists in the local database.");
                }

                existingDueAtUtc = ReadNullableDateTimeOffset(reader, 0);
                existingReminderMinutesBefore = reader.IsDBNull(1) ? null : reader.GetInt32(1);
                existingIsCompleted = reader.GetInt32(2) == 1;
                existingSnoozedUntilUtc = ReadNullableDateTimeOffset(reader, 3);
                existingScheduleVersion = reader.GetInt32(4);
            }

            var becameCompleted = !existingIsCompleted && task.IsCompleted;
            var reopened = existingIsCompleted && !task.IsCompleted;
            var dueChanged = existingDueAtUtc != task.DueAtUtc;
            var reminderChanged = existingReminderMinutesBefore != task.ReminderMinutesBefore;

            var cancelledEvents = 0;

            if (becameCompleted)
            {
                task.SnoozedUntilUtc = null;
                task.ReminderScheduleVersion = existingScheduleVersion;
                cancelledEvents = await CancelPendingReminderEventsAsync(
                    connection, transaction, task.Id, cancellationToken);
            }
            else if (reopened || dueChanged || reminderChanged)
            {
                task.ReminderScheduleVersion = existingScheduleVersion + 1;
                task.SnoozedUntilUtc = null;
                cancelledEvents = await CancelPendingReminderEventsAsync(
                    connection, transaction, task.Id, cancellationToken);
            }
            else
            {
                task.ReminderScheduleVersion = existingScheduleVersion;
                task.SnoozedUntilUtc = existingSnoozedUntilUtc;
            }

            using (var updateCommand = connection.CreateCommand())
            {
                updateCommand.Transaction = transaction;
                updateCommand.CommandText = """
                    UPDATE Tasks SET
                        Title = $title,
                        Description = $description,
                        DueAtUtc = $dueAtUtc,
                        Priority = $priority,
                        IsCompleted = $isCompleted,
                        CreatedAtUtc = $createdAtUtc,
                        UpdatedAtUtc = $updatedAtUtc,
                        CompletedAtUtc = $completedAtUtc,
                        ReminderMinutesBefore = $reminderMinutesBefore,
                        SnoozedUntilUtc = $snoozedUntilUtc,
                        ReminderScheduleVersion = $reminderScheduleVersion
                    WHERE Id = $id;
                    """;
                AddTaskParameters(updateCommand, task);
                var rowsAffected = await updateCommand.ExecuteNonQueryAsync(cancellationToken);
                if (rowsAffected == 0)
                {
                    throw new InvalidOperationException("The task no longer exists in the local database.");
                }
            }

            await transaction.CommitAsync(cancellationToken);
            return cancelledEvents;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<int> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            var cancelledEvents = await CancelPendingReminderEventsAsync(
                connection, transaction, id, cancellationToken);

            using (var deleteCommand = connection.CreateCommand())
            {
                deleteCommand.Transaction = transaction;
                deleteCommand.CommandText = "DELETE FROM Tasks WHERE Id = $id;";
                deleteCommand.Parameters.AddWithValue("$id", id.ToString("D"));
                await deleteCommand.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return cancelledEvents;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    internal static TaskItem ReadTaskItem(SqliteDataReader reader) =>
        new()
        {
            Id = Guid.Parse(reader.GetString(0)),
            Title = reader.GetString(1),
            Description = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
            DueAtUtc = ReadNullableDateTimeOffset(reader, 3),
            Priority = (TaskPriority)reader.GetInt32(4),
            IsCompleted = reader.GetInt32(5) == 1,
            CreatedAtUtc = ReadDateTimeOffset(reader.GetString(6)),
            UpdatedAtUtc = ReadDateTimeOffset(reader.GetString(7)),
            CompletedAtUtc = ReadNullableDateTimeOffset(reader, 8),
            ReminderMinutesBefore = reader.IsDBNull(9) ? null : reader.GetInt32(9),
            SnoozedUntilUtc = ReadNullableDateTimeOffset(reader, 10),
            ReminderScheduleVersion = reader.IsDBNull(11) ? 1 : reader.GetInt32(11)
        };

    internal static string FormatDateTimeOffset(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    internal static string? FormatNullableDateTimeOffset(DateTimeOffset? value) =>
        value.HasValue ? FormatDateTimeOffset(value.Value) : null;

    internal static DateTimeOffset ReadDateTimeOffset(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    internal static DateTimeOffset? ReadNullableDateTimeOffset(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : ReadDateTimeOffset(reader.GetString(ordinal));

    private static async Task<int> CancelPendingReminderEventsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        Guid taskId,
        CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE ReminderEvents
            SET Status = 'Cancelled'
            WHERE TaskId = $taskId AND Status = 'Pending';
            """;
        command.Parameters.AddWithValue("$taskId", taskId.ToString("D"));
        return await command.ExecuteNonQueryAsync(cancellationToken);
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
        command.Parameters.AddWithValue("$reminderMinutesBefore", (object?)task.ReminderMinutesBefore ?? DBNull.Value);
        command.Parameters.AddWithValue("$snoozedUntilUtc", (object?)FormatNullableDateTimeOffset(task.SnoozedUntilUtc) ?? DBNull.Value);
        command.Parameters.AddWithValue("$reminderScheduleVersion", Math.Max(1, task.ReminderScheduleVersion));
    }
}
