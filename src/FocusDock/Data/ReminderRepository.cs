using FocusDock.Models;
using Microsoft.Data.Sqlite;

namespace FocusDock.Data;

public sealed class ReminderRepository
{
    private readonly DatabaseService _database;

    public ReminderRepository(DatabaseService database)
    {
        _database = database;
    }

    public async Task<IReadOnlyList<TaskItem>> GetActiveReminderTasksAsync(CancellationToken cancellationToken = default)
    {
        var tasks = new List<TaskItem>();

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Title, Description, DueAtUtc, Priority, IsCompleted,
                   CreatedAtUtc, UpdatedAtUtc, CompletedAtUtc,
                   ReminderMinutesBefore, SnoozedUntilUtc, ReminderScheduleVersion
            FROM Tasks
            WHERE IsCompleted = 0
              AND (
                  (DueAtUtc IS NOT NULL AND ReminderMinutesBefore IS NOT NULL)
                  OR SnoozedUntilUtc IS NOT NULL
              );
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            tasks.Add(TaskRepository.ReadTaskItem(reader));
        }

        return tasks;
    }

    public async Task<bool> TryInsertReminderEventAsync(
        ReminderEvent reminderEvent,
        int expectedScheduleVersion,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            if (!await IsTaskEligibleForScheduledReminderAsync(
                    connection, transaction, reminderEvent.TaskId, expectedScheduleVersion, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            var inserted = await InsertEventIfAbsentAsync(connection, transaction, reminderEvent, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return inserted;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<bool> TryInsertSnoozedEventAndClearSnoozeAsync(
        ReminderEvent reminderEvent,
        int expectedScheduleVersion,
        DateTimeOffset expectedSnoozedUntilUtc,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            var expectedSnoozeString = TaskRepository.FormatDateTimeOffset(expectedSnoozedUntilUtc);

            using (var checkCommand = connection.CreateCommand())
            {
                checkCommand.Transaction = transaction;
                checkCommand.CommandText = """
                    SELECT COUNT(1)
                    FROM Tasks
                    WHERE Id = $taskId
                      AND IsCompleted = 0
                      AND ReminderScheduleVersion = $version
                      AND SnoozedUntilUtc = $snoozedUntilUtc;
                    """;
                checkCommand.Parameters.AddWithValue("$taskId", reminderEvent.TaskId.ToString("D"));
                checkCommand.Parameters.AddWithValue("$version", expectedScheduleVersion);
                checkCommand.Parameters.AddWithValue("$snoozedUntilUtc", expectedSnoozeString);

                var count = Convert.ToInt32(await checkCommand.ExecuteScalarAsync(cancellationToken) ?? 0);
                if (count == 0)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return false;
                }
            }

            var inserted = await InsertEventIfAbsentAsync(connection, transaction, reminderEvent, cancellationToken);

            using (var clearCommand = connection.CreateCommand())
            {
                clearCommand.Transaction = transaction;
                clearCommand.CommandText = """
                    UPDATE Tasks
                    SET SnoozedUntilUtc = NULL,
                        UpdatedAtUtc = $updatedAtUtc
                    WHERE Id = $taskId
                      AND SnoozedUntilUtc = $snoozedUntilUtc;
                    """;
                clearCommand.Parameters.AddWithValue("$taskId", reminderEvent.TaskId.ToString("D"));
                clearCommand.Parameters.AddWithValue("$snoozedUntilUtc", expectedSnoozeString);
                clearCommand.Parameters.AddWithValue("$updatedAtUtc", TaskRepository.FormatDateTimeOffset(nowUtc));
                await clearCommand.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return inserted;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task SetSnoozeAsync(
        Guid taskId,
        DateTimeOffset snoozedUntilUtc,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            using (var selectCommand = connection.CreateCommand())
            {
                selectCommand.Transaction = transaction;
                selectCommand.CommandText = "SELECT IsCompleted FROM Tasks WHERE Id = $id;";
                selectCommand.Parameters.AddWithValue("$id", taskId.ToString("D"));

                var result = await selectCommand.ExecuteScalarAsync(cancellationToken);
                if (result is null || result == DBNull.Value)
                {
                    throw new InvalidOperationException("The task no longer exists in the local database.");
                }

                if (Convert.ToInt32(result) == 1)
                {
                    throw new InvalidOperationException("Completed tasks cannot be snoozed.");
                }
            }

            using (var updateCommand = connection.CreateCommand())
            {
                updateCommand.Transaction = transaction;
                updateCommand.CommandText = """
                    UPDATE Tasks
                    SET SnoozedUntilUtc = $snoozedUntilUtc,
                        UpdatedAtUtc = $updatedAtUtc
                    WHERE Id = $id AND IsCompleted = 0;
                    """;
                updateCommand.Parameters.AddWithValue("$id", taskId.ToString("D"));
                updateCommand.Parameters.AddWithValue("$snoozedUntilUtc", TaskRepository.FormatDateTimeOffset(snoozedUntilUtc));
                updateCommand.Parameters.AddWithValue("$updatedAtUtc", TaskRepository.FormatDateTimeOffset(updatedAtUtc));

                var affected = await updateCommand.ExecuteNonQueryAsync(cancellationToken);
                if (affected == 0)
                {
                    throw new InvalidOperationException("The task is no longer active and cannot be snoozed.");
                }
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<IReadOnlyList<ReminderEvent>> GetPendingEventsAsync(CancellationToken cancellationToken = default)
    {
        var events = new List<ReminderEvent>();

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT e.Id, e.TaskId, e.EventType, e.ScheduledAtUtc,
                   e.CreatedAtUtc, e.Status, e.DeduplicationKey
            FROM ReminderEvents e
            INNER JOIN Tasks t ON t.Id = e.TaskId
            WHERE e.Status = 'Pending' AND t.IsCompleted = 0
            ORDER BY e.ScheduledAtUtc ASC, e.CreatedAtUtc ASC;
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            events.Add(ReadReminderEvent(reader));
        }

        return events;
    }

    public async Task<ReminderEvent?> GetEventByIdAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, TaskId, EventType, ScheduledAtUtc, CreatedAtUtc, Status, DeduplicationKey
            FROM ReminderEvents
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", eventId.ToString("D"));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadReminderEvent(reader) : null;
    }

    public async Task<bool> MarkEventDeliveredAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE ReminderEvents
            SET Status = 'Delivered'
            WHERE Id = $id AND Status = 'Pending';
            """;
        command.Parameters.AddWithValue("$id", eventId.ToString("D"));

        var affected = await command.ExecuteNonQueryAsync(cancellationToken);
        return affected > 0;
    }

    public async Task<int> CancelPendingEventsForTaskAsync(Guid taskId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE ReminderEvents
            SET Status = 'Cancelled'
            WHERE TaskId = $taskId AND Status = 'Pending';
            """;
        command.Parameters.AddWithValue("$taskId", taskId.ToString("D"));

        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> CancelEventByIdAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);

        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE ReminderEvents
            SET Status = 'Cancelled'
            WHERE Id = $id AND Status = 'Pending';
            """;
        command.Parameters.AddWithValue("$id", eventId.ToString("D"));

        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    private static async Task<bool> IsTaskEligibleForScheduledReminderAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        Guid taskId,
        int expectedScheduleVersion,
        CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT COUNT(1)
            FROM Tasks
            WHERE Id = $taskId
              AND IsCompleted = 0
              AND DueAtUtc IS NOT NULL
              AND ReminderMinutesBefore IS NOT NULL
              AND ReminderScheduleVersion = $version;
            """;
        command.Parameters.AddWithValue("$taskId", taskId.ToString("D"));
        command.Parameters.AddWithValue("$version", expectedScheduleVersion);

        var count = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken) ?? 0);
        return count > 0;
    }

    private static async Task<bool> InsertEventIfAbsentAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        ReminderEvent reminderEvent,
        CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT OR IGNORE INTO ReminderEvents (
                Id, TaskId, EventType, ScheduledAtUtc, CreatedAtUtc, Status, DeduplicationKey
            ) VALUES (
                $id, $taskId, $eventType, $scheduledAtUtc, $createdAtUtc, $status, $deduplicationKey
            );
            """;
        command.Parameters.AddWithValue("$id", reminderEvent.Id.ToString("D"));
        command.Parameters.AddWithValue("$taskId", reminderEvent.TaskId.ToString("D"));
        command.Parameters.AddWithValue("$eventType", reminderEvent.EventType.ToString());
        command.Parameters.AddWithValue("$scheduledAtUtc", TaskRepository.FormatDateTimeOffset(reminderEvent.ScheduledAtUtc));
        command.Parameters.AddWithValue("$createdAtUtc", TaskRepository.FormatDateTimeOffset(reminderEvent.CreatedAtUtc));
        command.Parameters.AddWithValue("$status", reminderEvent.Status.ToString());
        command.Parameters.AddWithValue("$deduplicationKey", reminderEvent.DeduplicationKey);

        var inserted = await command.ExecuteNonQueryAsync(cancellationToken);
        return inserted > 0;
    }

    private static ReminderEvent ReadReminderEvent(SqliteDataReader reader) =>
        new()
        {
            Id = Guid.Parse(reader.GetString(0)),
            TaskId = Guid.Parse(reader.GetString(1)),
            EventType = Enum.Parse<ReminderEventType>(reader.GetString(2), ignoreCase: false),
            ScheduledAtUtc = TaskRepository.ReadDateTimeOffset(reader.GetString(3)),
            CreatedAtUtc = TaskRepository.ReadDateTimeOffset(reader.GetString(4)),
            Status = Enum.Parse<ReminderEventStatus>(reader.GetString(5), ignoreCase: false),
            DeduplicationKey = reader.GetString(6)
        };
}
