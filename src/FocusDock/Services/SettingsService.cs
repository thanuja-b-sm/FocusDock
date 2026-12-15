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
    private bool _settingsLoadedSuccessfully;

    public string SettingsFilePath { get; }
    public string? LoadError { get; private set; }

    public SettingsService()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _settingsDirectory = Path.Combine(localAppData, "FocusDock");
        SettingsFilePath = Path.Combine(_settingsDirectory, "settings.json");
    }

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        _settingsLoadedSuccessfully = false;
        LoadError = null;

        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                _settingsLoadedSuccessfully = true;
                return new AppSettings();
            }

            await using var stream = new FileStream(
                SettingsFilePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite);

            if (stream.Length == 0)
            {
                throw new JsonException("The settings file is empty.");
            }

            var settings = await JsonSerializer.DeserializeAsync<AppSettings>(
                stream,
                SerializerOptions,
                cancellationToken);

            if (settings is null)
            {
                throw new JsonException("The settings file does not contain a settings object.");
            }

            settings.Normalize();
            _settingsLoadedSuccessfully = true;
            return settings;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            LoadError = $"FocusDock couldn't load settings from '{SettingsFilePath}'. The existing file was left unchanged. Check that it is readable and contains valid JSON. Details: {ex.Message}";
            return new AppSettings();
        }
    }

    public string? Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (!_settingsLoadedSuccessfully)
        {
            return $"FocusDock won't save settings because the existing settings file at '{SettingsFilePath}' could not be loaded. The file was left unchanged. Correct the file and restart FocusDock before changing settings.";
        }

        lock (_saveLock)
        {
            var tempPath = Path.Combine(_settingsDirectory, $"settings.{Guid.NewGuid():N}.tmp");

            try
            {
                Directory.CreateDirectory(_settingsDirectory);
                settings.Normalize();

                var json = JsonSerializer.Serialize(settings, SerializerOptions);
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, SettingsFilePath, overwrite: true);
                return null;
            }
            catch (Exception ex)
            {
                return $"FocusDock couldn't save settings to '{SettingsFilePath}'. Check that the folder is writable and the drive has free space. Details: {ex.Message}";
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
