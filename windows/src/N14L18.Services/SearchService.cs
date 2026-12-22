using N14L18.Core;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;
using N14L18.Core.Validation;

namespace N14L18.Services;

/// <summary>
/// Offline local search service scoped strictly to the selected root directory.
/// Protects against symlink/junction loops and reports skipped inaccessible folders.
/// </summary>
public sealed class SearchService : ISearchService
{
    private readonly ILoggingService? _log;

    public SearchService(ILoggingService? log = null)
    {
        _log = log;
    }

    public Task SearchAsync(
        SearchOptions options,
        Action<SearchResultItem> onMatch,
        IProgress<SearchProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (string.IsNullOrWhiteSpace(options.RootPath) || !Directory.Exists(options.RootPath))
            {
                progress?.Report(new SearchProgress { IsComplete = true, SkippedFolders = 1, CurrentPath = options.RootPath });
                return;
            }

            string query = options.Query.Trim();
            var allowedExts = ParseExtensions(options.ExtensionFilter);
            var visitedDirs = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            var stack = new Stack<string>();
            stack.Push(Path.GetFullPath(options.RootPath));

            int scannedItems = 0;
            int scannedDirs = 0;
            int matches = 0;
            int skippedFolders = 0;
            bool hitLimit = false;
            bool cancelled = false;
            long lastReportTick = Environment.TickCount64;

            while (stack.Count > 0)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                string dirPath = stack.Pop();
                if (!visitedDirs.Add(dirPath)) continue;

                scannedDirs++;
                IEnumerable<FileSystemInfo> entries;
                try
                {
                    var di = new DirectoryInfo(dirPath);
                    if (scannedDirs > 1 && PathValidator.IsReparsePoint(di) && !options.FollowSymlinks)
                    {
                        skippedFolders++;
                        continue;
                    }
                    entries = di.EnumerateFileSystemInfos("*", new EnumerationOptions
                    {
                        IgnoreInaccessible = false,
                        RecurseSubdirectories = false,
                        ReturnSpecialDirectories = false,
                        AttributesToSkip = 0
                    }).ToList();
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    skippedFolders++;
                    _log?.Warning($"Search skipped inaccessible folder '{dirPath}': {ex.Message}");
                    continue;
                }

                foreach (var entry in entries)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        cancelled = true;
                        break;
                    }

                    scannedItems++;
                    FileAttributes attrs;
                    try { attrs = entry.Attributes; }
                    catch { skippedFolders++; continue; }

                    bool isHidden = (attrs & FileAttributes.Hidden) != 0 || (!OperatingSystem.IsWindows() && entry.Name.StartsWith('.'));
                    bool isSystem = (attrs & FileAttributes.System) != 0;
                    if (isHidden && !options.IncludeHidden) continue;
                    if (isSystem && !options.IncludeSystem) continue;

                    bool isDir = entry is DirectoryInfo;
                    if (isDir && options.SearchSubfolders)
                    {
                        if (!PathValidator.IsReparsePoint(entry) || options.FollowSymlinks)
                            stack.Push(entry.FullName);
                    }

                    // Filter by FilesOnly / FoldersOnly
                    if (options.ItemFilter == SearchItemFilter.FilesOnly && isDir) continue;
                    if (options.ItemFilter == SearchItemFilter.FoldersOnly && !isDir) continue;

                    string ext = isDir ? string.Empty : entry.Extension;
                    if (allowedExts.Count > 0 && (isDir || !allowedExts.Contains(ext)))
                        continue;

                    long size = 0;
                    DateTime? modified = null;
                    try
                    {
                        if (!isDir && entry is FileInfo fi) size = fi.Length;
                        modified = entry.LastWriteTime;
                    }
                    catch { }

                    if (options.MinSizeBytes.HasValue || options.MaxSizeBytes.HasValue)
                    {
                        if (isDir) continue;
                        if (options.MinSizeBytes.HasValue && size < options.MinSizeBytes.Value) continue;
                        if (options.MaxSizeBytes.HasValue && size > options.MaxSizeBytes.Value) continue;
                    }

                    if (options.ModifiedAfter.HasValue && (!modified.HasValue || modified.Value < options.ModifiedAfter.Value))
                        continue;
                    if (options.ModifiedBefore.HasValue && (!modified.HasValue || modified.Value > options.ModifiedBefore.Value))
                        continue;

                    bool nameMatch = string.IsNullOrEmpty(query) ||
                        entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase);

                    string? snippet = null;
                    bool contentMatch = false;

                    if (!nameMatch && options.SearchFileContents && !isDir && !string.IsNullOrEmpty(query))
                    {
                        if (size <= options.MaxContentFileSizeBytes && AppConstants.DefaultTextExtensions.Contains(ext))
                        {
                            snippet = FindPlainTextSnippet(entry.FullName, query, cancellationToken);
                            contentMatch = snippet != null;
                        }
                    }

                    if (!nameMatch && !contentMatch) continue;

                    var fileItem = new FileItem
                    {
                        Name = entry.Name,
                        FullPath = entry.FullName,
                        Extension = ext,
                        TypeDescription = isDir ? "File folder" : FileSystemService.DescribeExtension(ext),
                        Kind = isDir ? EntryKind.Folder : EntryKind.File,
                        IsHidden = isHidden,
                        IsSystem = isSystem,
                        IsReadOnly = (attrs & FileAttributes.ReadOnly) != 0,
                        IsReparsePoint = (attrs & FileAttributes.ReparsePoint) != 0,
                        Size = size,
                        DateModified = modified,
                        Attributes = attrs
                    };

                    onMatch(new SearchResultItem
                    {
                        Item = fileItem,
                        FolderPath = Path.GetDirectoryName(entry.FullName) ?? dirPath,
                        MatchSnippet = snippet
                    });

                    matches++;
                    if (matches >= options.MaxResults)
                    {
                        hitLimit = true;
                        break;
                    }
                }

                if (cancelled || hitLimit) break;

                long now = Environment.TickCount64;
                if (now - lastReportTick >= 100)
                {
                    lastReportTick = now;
                    progress?.Report(new SearchProgress
                    {
                        ItemsScanned = scannedItems,
                        DirectoriesScanned = scannedDirs,
                        MatchesFound = matches,
                        SkippedFolders = skippedFolders,
                        CurrentPath = dirPath
                    });
                }
            }

            progress?.Report(new SearchProgress
            {
                ItemsScanned = scannedItems,
                DirectoriesScanned = scannedDirs,
                MatchesFound = matches,
                SkippedFolders = skippedFolders,
                CurrentPath = options.RootPath,
                IsComplete = true,
                WasCancelled = cancelled,
                HitResultLimit = hitLimit
            });
        });
    }

    private static HashSet<string> ParseExtensions(string raw)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw)) return set;
        foreach (string token in raw.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            string ext = token.Trim().TrimStart('*');
            if (string.IsNullOrEmpty(ext)) continue;
            if (!ext.StartsWith('.')) ext = "." + ext;
            set.Add(ext);
        }
        return set;
    }

    private static string? FindPlainTextSnippet(string filePath, string query, CancellationToken ct)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            // Skip likely binary files by probing first 1 KB for null bytes
            byte[] probe = new byte[Math.Min(1024, (int)Math.Min(fs.Length, 1024))];
            int read = fs.Read(probe, 0, probe.Length);
            if (probe.AsSpan(0, read).Contains((byte)0)) return null;
            fs.Position = 0;

            using var reader = new StreamReader(fs, detectEncodingFromByteOrderMarks: true);
            string? line;
            int lineNum = 0;
            while ((line = reader.ReadLine()) != null)
            {
                ct.ThrowIfCancellationRequested();
                lineNum++;
                int idx = line.IndexOf(query, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    int start = Math.Max(0, idx - 30);
                    int len = Math.Min(line.Length - start, 100);
                    string excerpt = line.Substring(start, len).Trim();
                    return $"Line {lineNum}: {excerpt}";
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }
        return null;
    }
}
