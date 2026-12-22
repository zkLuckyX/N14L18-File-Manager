using System.Text.Json;
using System.Text.Json.Serialization;
using N14L18.Core;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.Services;

public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _settingsPath;
    private readonly ILoggingService? _log;
    private AppSettings _current = new();

    public SettingsService(string? settingsPath = null, ILoggingService? log = null)
    {
        _settingsPath = string.IsNullOrWhiteSpace(settingsPath) ? AppConstants.GetSettingsPath() : settingsPath;
        _log = log;
    }

    public AppSettings Current => _current;

    public event EventHandler<AppSettings>? SettingsChanged;

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                string json = File.ReadAllText(_settingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded != null)
                {
                    loaded.Sanitize();
                    _current = loaded;
                    return _current.Clone();
                }
            }
        }
        catch (Exception ex)
        {
            _log?.Warning($"Corrupted or unreadable settings file; falling back to defaults. ({ex.Message})");
            try
            {
                if (File.Exists(_settingsPath))
                {
                    string backup = _settingsPath + ".bak";
                    File.Copy(_settingsPath, backup, overwrite: true);
                }
            }
            catch { }
        }

        _current = new AppSettings();
        _current.Sanitize();
        return _current.Clone();
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Sanitize();
        _current = settings.Clone();

        try
        {
            string? dir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string tempPath = _settingsPath + ".tmp";
            string json = JsonSerializer.Serialize(_current, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _settingsPath, overwrite: true);
        }
        catch (Exception ex)
        {
            _log?.Error("Failed to save settings.", ex);
        }

        SettingsChanged?.Invoke(this, _current.Clone());
    }

    public AppSettings ResetToDefaults()
    {
        var defaults = new AppSettings();
        defaults.Sanitize();
        Save(defaults);
        return defaults.Clone();
    }
}
