using System.Text.Json;
using N14L18.Core;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.Services;

public sealed class RecentLocationsService : IRecentLocationsService
{
    private readonly string _path;
    private readonly ILoggingService? _log;
    private List<string> _locations = new();

    public RecentLocationsService(string? filePath = null, ILoggingService? log = null)
    {
        _path = string.IsNullOrWhiteSpace(filePath) ? AppConstants.GetRecentLocationsPath() : filePath;
        _log = log;
    }

    public IReadOnlyList<string> Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var loaded = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_path));
                if (loaded != null)
                {
                    _locations = loaded.Where(p => !string.IsNullOrWhiteSpace(p) && !AppConstants.IsVirtualPath(p))
                        .Take(AppConstants.MaxRecentLocations)
                        .ToList();
                    return _locations.ToList();
                }
            }
        }
        catch (Exception ex)
        {
            _log?.Warning($"Could not read recent locations. ({ex.Message})");
        }
        _locations = new List<string>();
        return Array.Empty<string>();
    }

    public void Record(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || AppConstants.IsVirtualPath(path)) return;
        StringComparison cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        _locations.RemoveAll(p => string.Equals(p, path, cmp));
        _locations.Insert(0, path);
        if (_locations.Count > AppConstants.MaxRecentLocations)
            _locations.RemoveRange(AppConstants.MaxRecentLocations, _locations.Count - AppConstants.MaxRecentLocations);
        Persist();
    }

    public void Clear()
    {
        _locations.Clear();
        Persist();
    }

    private void Persist()
    {
        try
        {
            string? dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_locations));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            _log?.Error("Failed to persist recent locations.", ex);
        }
    }
}

public sealed class SavedSearchService : ISavedSearchService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path;
    private readonly ILoggingService? _log;
    private List<SavedSearch> _items = new();

    public SavedSearchService(string? filePath = null, ILoggingService? log = null)
    {
        _path = string.IsNullOrWhiteSpace(filePath) ? AppConstants.GetSavedSearchesPath() : filePath;
        _log = log;
    }

    public IReadOnlyList<SavedSearch> Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var loaded = JsonSerializer.Deserialize<List<SavedSearch>>(File.ReadAllText(_path), JsonOptions);
                if (loaded != null)
                {
                    _items = loaded;
                    return _items.ToList();
                }
            }
        }
        catch (Exception ex)
        {
            _log?.Warning($"Could not load saved searches. ({ex.Message})");
        }
        _items = new List<SavedSearch>();
        return Array.Empty<SavedSearch>();
    }

    public void Save(IReadOnlyList<SavedSearch> searches)
    {
        _items = searches.ToList();
        try
        {
            string? dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_items, JsonOptions));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            _log?.Error("Failed to save searches.", ex);
        }
    }

    public SavedSearch Add(SavedSearch search)
    {
        _items.Add(search);
        Save(_items);
        return search;
    }

    public void Remove(string id)
    {
        int removed = _items.RemoveAll(s => s.Id == id);
        if (removed > 0) Save(_items);
    }
}
