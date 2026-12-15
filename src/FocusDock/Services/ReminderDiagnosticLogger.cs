using System.Globalization;
using System.IO;

namespace FocusDock.Services;

public sealed class ReminderDiagnosticLogger
{
    private readonly Lock _writeLock = new();
    private readonly string _logDirectory;

    public string LogFilePath { get; }

    public ReminderDiagnosticLogger()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _logDirectory = Path.Combine(localAppData, "FocusDock", "logs");
        LogFilePath = Path.Combine(_logDirectory, "reminder-engine.log");
    }

    public void Log(string category, string message)
    {
        var timestamp = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        var line = $"{timestamp} [{category}] {message}{Environment.NewLine}";

        lock (_writeLock)
        {
            try
            {
                Directory.CreateDirectory(_logDirectory);
                File.AppendAllText(LogFilePath, line);
            }
            catch
            {
                // Diagnostic logging must never disrupt reminder scheduling or task operations.
            }
        }
    }
}
