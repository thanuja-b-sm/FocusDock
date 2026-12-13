using System.IO;
using System.Text.Json;
using FocusDock.Models;

namespace FocusDock.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly Lock _saveLock = new();
    private readonly string _settingsDirectory;

    public string SettingsFilePath { get; }

    public SettingsService()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _settingsDirectory = Path.Combine(localAppData, "FocusDock");
        SettingsFilePath = Path.Combine(_settingsDirectory, "settings.json");
    }

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                return new AppSettings();
            }

            await using var stream = new FileStream(
                SettingsFilePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite);

            if (stream.Length == 0)
            {
                return new AppSettings();
            }

            var settings = await JsonSerializer.DeserializeAsync<AppSettings>(
                stream,
                SerializerOptions,
                cancellationToken);

            if (settings is null)
            {
                return new AppSettings();
            }

            settings.Window ??= new WindowSettings();
            settings.Window.Normalize();
            settings.Startup ??= new StartupSettings();
            return settings;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        lock (_saveLock)
        {
            var tempPath = Path.Combine(_settingsDirectory, $"settings.{Guid.NewGuid():N}.tmp");

            try
            {
                Directory.CreateDirectory(_settingsDirectory);
                settings.Window ??= new WindowSettings();
                settings.Window.Normalize();
                settings.Startup ??= new StartupSettings();

                var json = JsonSerializer.Serialize(settings, SerializerOptions);
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, SettingsFilePath, overwrite: true);
            }
            catch
            {
                // Ignore persistence failures so window operations and shutdown are never blocked.
            }
            finally
            {
                TryDeleteTempFile(tempPath);
            }
        }
    }

    private static void TryDeleteTempFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch
        {
            // Ignore cleanup errors.
        }
    }
}
