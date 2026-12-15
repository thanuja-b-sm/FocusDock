using System.IO;
using Microsoft.Data.Sqlite;

namespace FocusDock.Data;

public sealed class DatabaseService
{
    public const int CurrentSchemaVersion = 2;

    private readonly string _connectionString;

    public string DatabasePath { get; }

    public DatabaseService()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dataDirectory = Path.Combine(localAppData, "FocusDock", "data");
        Directory.CreateDirectory(dataDirectory);

        DatabasePath = Path.Combine(dataDirectory, "focusdock.db");
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Default,
            DefaultTimeout = 5
        };
        _connectionString = builder.ToString();
    }

    public SqliteConnection CreateConnection() => new(_connectionString);

    public async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = CreateConnection();
        try
        {
            await connection.OpenAsync(cancellationToken);

            using var pragmaCommand = connection.CreateCommand();
            pragmaCommand.CommandText = "PRAGMA busy_timeout = 5000;";
            await pragmaCommand.ExecuteNonQueryAsync(cancellationToken);

            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);

        using var versionCommand = connection.CreateCommand();
        versionCommand.CommandText = "PRAGMA user_version;";
        var versionValue = await versionCommand.ExecuteScalarAsync(cancellationToken);
        var existingVersion = Convert.ToInt32(versionValue ?? 0);
        if (existingVersion > CurrentSchemaVersion)
        {
            throw new InvalidOperationException(
                $"The FocusDock database is newer than this application (schema {existingVersion}). Update FocusDock before opening this database.");
        }

        using var walCommand = connection.CreateCommand();
        walCommand.CommandText = """
            PRAGMA journal_mode = WAL;
            PRAGMA busy_timeout = 5000;
            """;
        await walCommand.ExecuteNonQueryAsync(cancellationToken);

        if (existingVersion < 1)
        {
            await ApplyMigrationV1Async(connection, cancellationToken);
        }

        if (existingVersion < 2)
        {
            await ApplyMigrationV2Async(connection, cancellationToken);
        }
    }

    private static async Task ApplyMigrationV1Async(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                CREATE TABLE IF NOT EXISTS Tasks (
                    Id TEXT NOT NULL PRIMARY KEY,
                    Title TEXT NOT NULL,
                    Description TEXT NOT NULL DEFAULT '',
                    DueAtUtc TEXT NULL,
                    Priority INTEGER NOT NULL DEFAULT 1,
                    IsCompleted INTEGER NOT NULL DEFAULT 0,
                    CreatedAtUtc TEXT NOT NULL,
                    UpdatedAtUtc TEXT NOT NULL,
                    CompletedAtUtc TEXT NULL
                );

                CREATE INDEX IF NOT EXISTS IX_Tasks_IsCompleted
                    ON Tasks (IsCompleted);

                CREATE INDEX IF NOT EXISTS IX_Tasks_DueAtUtc
                    ON Tasks (DueAtUtc);

                PRAGMA user_version = 1;
                """;
            await command.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static async Task ApplyMigrationV2Async(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            var existingColumns = await GetTableColumnsAsync(connection, transaction, "Tasks", cancellationToken);

            if (!existingColumns.Contains("ReminderMinutesBefore"))
            {
                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    "ALTER TABLE Tasks ADD COLUMN ReminderMinutesBefore INTEGER NULL;",
                    cancellationToken);
            }

            if (!existingColumns.Contains("SnoozedUntilUtc"))
            {
                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    "ALTER TABLE Tasks ADD COLUMN SnoozedUntilUtc TEXT NULL;",
                    cancellationToken);
            }

            if (!existingColumns.Contains("ReminderScheduleVersion"))
            {
                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    "ALTER TABLE Tasks ADD COLUMN ReminderScheduleVersion INTEGER NOT NULL DEFAULT 1;",
                    cancellationToken);
            }

            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                CREATE TABLE IF NOT EXISTS ReminderEvents (
                    Id TEXT NOT NULL PRIMARY KEY,
                    TaskId TEXT NOT NULL,
                    EventType TEXT NOT NULL,
                    ScheduledAtUtc TEXT NOT NULL,
                    CreatedAtUtc TEXT NOT NULL,
                    Status TEXT NOT NULL,
                    DeduplicationKey TEXT NOT NULL UNIQUE
                );

                CREATE INDEX IF NOT EXISTS IX_ReminderEvents_Status_ScheduledAtUtc
                    ON ReminderEvents (Status, ScheduledAtUtc);

                CREATE INDEX IF NOT EXISTS IX_ReminderEvents_TaskId
                    ON ReminderEvents (TaskId);

                PRAGMA user_version = 2;
                """,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static async Task<HashSet<string>> GetTableColumnsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string tableName,
        CancellationToken cancellationToken)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"PRAGMA table_info({tableName});";

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            columns.Add(reader.GetString(1));
        }

        return columns;
    }

    private static async Task ExecuteInTransactionAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql,
        CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
