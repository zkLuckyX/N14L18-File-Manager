using System.Text.Json;
using N14L18.Core;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.Services;

public sealed class BookmarkService : IBookmarkService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path;
    private readonly ILoggingService? _log;
    private List<BookmarkItem> _items = new();

    public BookmarkService(string? filePath = null, ILoggingService? log = null)
    {
        _path = string.IsNullOrWhiteSpace(filePath) ? AppConstants.GetBookmarksPath() : filePath;
        _log = log;
    }

    public IReadOnlyList<BookmarkItem> Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                string json = File.ReadAllText(_path);
                var loaded = JsonSerializer.Deserialize<List<BookmarkItem>>(json, JsonOptions);
                if (loaded != null)
                {
                    _items = loaded
                        .Where(b => !string.IsNullOrWhiteSpace(b.Path))
                        .OrderBy(b => b.Order)
                        .ToList();
                    RefreshAvailability();
                    return _items.Select(Clone).ToList();
                }
            }
        }
        catch (Exception ex)
        {
            _log?.Warning($"Could not load bookmarks; resetting list. ({ex.Message})");
        }

        _items = new List<BookmarkItem>();
        return Array.Empty<BookmarkItem>();
    }

    public void Save(IReadOnlyList<BookmarkItem> bookmarks)
    {
        _items = bookmarks.Select((b, idx) =>
        {
            var c = Clone(b);
            c.Order = idx;
            return c;
        }).ToList();

        try
        {
            string? dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            string tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_items, JsonOptions));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            _log?.Error("Failed to save bookmarks.", ex);
        }
    }

    public BookmarkItem Add(string path, string? label = null)
    {
        var existing = _items.FirstOrDefault(b =>
            string.Equals(b.Path, path, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
        if (existing != null)
            return Clone(existing);

        string displayLabel = string.IsNullOrWhiteSpace(label)
            ? (Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) is { Length: > 0 } name ? name : path)
            : label.Trim();

        var item = new BookmarkItem
        {
            Id = Guid.NewGuid().ToString("N"),
            Label = displayLabel,
            Path = path,
            Order = _items.Count,
            IsAvailable = AppConstants.IsVirtualPath(path) || Directory.Exists(path)
        };
        _items.Add(item);
        Save(_items);
        return Clone(item);
    }

    public void Remove(string id)
    {
        int removed = _items.RemoveAll(b => b.Id == id);
        if (removed > 0) Save(_items);
    }

    public void Rename(string id, string newLabel)
    {
        if (string.IsNullOrWhiteSpace(newLabel)) return;
        var item = _items.FirstOrDefault(b => b.Id == id);
        if (item == null) return;
        item.Label = newLabel.Trim();
        Save(_items);
    }

    public void Reorder(IReadOnlyList<string> orderedIds)
    {
        var byId = _items.ToDictionary(b => b.Id);
        var reordered = new List<BookmarkItem>();
        foreach (string id in orderedIds)
        {
            if (byId.Remove(id, out var item))
                reordered.Add(item);
        }
        reordered.AddRange(byId.Values);
        Save(reordered);
    }

    public void RefreshAvailability()
    {
        foreach (var item in _items)
        {
            item.IsAvailable = AppConstants.IsVirtualPath(item.Path) || Directory.Exists(item.Path);
        }
    }

    private static BookmarkItem Clone(BookmarkItem b) => new()
    {
        Id = b.Id,
        Label = b.Label,
        Path = b.Path,
        Order = b.Order,
        IsAvailable = b.IsAvailable
    };
}
