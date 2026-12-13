using System.IO;
using Microsoft.Data.Sqlite;

namespace FocusDock.Data;

public sealed class DatabaseService
{
    public const int CurrentSchemaVersion = 1;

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
            Cache = SqliteCacheMode.Shared
        };
        _connectionString = builder.ToString();
    }

    public SqliteConnection CreateConnection() => new(_connectionString);

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        using var versionCommand = connection.CreateCommand();
        versionCommand.CommandText = "PRAGMA user_version;";
        var versionValue = await versionCommand.ExecuteScalarAsync(cancellationToken);
        var existingVersion = Convert.ToInt32(versionValue ?? 0);
        if (existingVersion > CurrentSchemaVersion)
        {
            throw new InvalidOperationException(
                $"The FocusDock database is newer than this application (schema {existingVersion}). Update FocusDock before opening this database.");
        }

        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;
            PRAGMA busy_timeout = 5000;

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

            """;
        await command.ExecuteNonQueryAsync(cancellationToken);

        if (existingVersion < CurrentSchemaVersion)
        {
            using var updateVersionCommand = connection.CreateCommand();
            updateVersionCommand.CommandText = $"PRAGMA user_version = {CurrentSchemaVersion};";
            await updateVersionCommand.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
