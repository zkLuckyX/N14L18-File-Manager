using System.Diagnostics;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;
using N14L18.Core.Validation;

namespace N14L18.Services;

/// <summary>
/// Cancellable, permission-aware, symlink-safe recursive folder size calculator and analyser.
/// </summary>
public sealed class FolderSizeService : IFolderSizeService
{
    public Task<FolderSizeStats> CalculateFolderStatsAsync(
        string path,
        bool followSymlinks = false,
        IProgress<FolderSizeStats>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            long totalBytes = 0;
            int fileCount = 0;
            int folderCount = 0;
            int skipped = 0;
            bool cancelled = false;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var stack = new Stack<string>();
            stack.Push(path);
            long lastTick = Environment.TickCount64;

            while (stack.Count > 0)
            {
                if (cancellationToken.IsCancellationRequested) { cancelled = true; break; }
                string current = stack.Pop();
                if (!visited.Add(Path.GetFullPath(current))) continue;

                try
                {
                    var di = new DirectoryInfo(current);
                    if (visited.Count > 1 && PathValidator.IsReparsePoint(di) && !followSymlinks) { skipped++; continue; }

                    foreach (var entry in di.EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 }))
                    {
                        if (cancellationToken.IsCancellationRequested) { cancelled = true; break; }
                        if (entry is DirectoryInfo sub)
                        {
                            folderCount++;
                            if (!PathValidator.IsReparsePoint(sub) || followSymlinks) stack.Push(sub.FullName);
                        }
                        else if (entry is FileInfo fi)
                        {
                            fileCount++;
                            try { totalBytes += fi.Length; } catch { }
                        }
                    }
                }
                catch
                {
                    skipped++;
                }

                long now = Environment.TickCount64;
                if (now - lastTick >= 150)
                {
                    lastTick = now;
                    progress?.Report(new FolderSizeStats { TotalBytes = totalBytes, FileCount = fileCount, FolderCount = folderCount, SkippedFolders = skipped });
                }
            }

            var final = new FolderSizeStats
            {
                TotalBytes = totalBytes,
                FileCount = fileCount,
                FolderCount = folderCount,
                SkippedFolders = skipped,
                WasCancelled = cancelled
            };
            progress?.Report(final);
            return final;
        }, cancellationToken);
    }

    public Task<FolderSizeAnalysisResult> AnalyzeAsync(
        string rootPath,
        bool followSymlinks = false,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            int skipped = 0;
            bool cancelled = false;
            var visited = new HashSet<string>(StringComparer.Ordinal);

            FolderSizeNode ScanNode(string dirPath, int depth)
            {
                var node = new FolderSizeNode
                {
                    Name = Path.GetFileName(dirPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) is { Length: > 0 } n ? n : dirPath,
                    FullPath = dirPath,
                    IsDirectory = true
                };

                if (cancellationToken.IsCancellationRequested) { cancelled = true; return node; }
                if (!visited.Add(Path.GetFullPath(dirPath))) return node;

                if (depth <= 2) progress?.Report(dirPath);

                try
                {
                    var di = new DirectoryInfo(dirPath);
                    if (depth > 0 && PathValidator.IsReparsePoint(di) && !followSymlinks)
                    {
                        skipped++;
                        return node;
                    }

                    long size = 0;
                    int files = 0, folders = 0;
                    var directChildren = new List<FolderSizeNode>();

                    foreach (var entry in di.EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 }))
                    {
                        if (cancellationToken.IsCancellationRequested) { cancelled = true; break; }
                        if (entry is DirectoryInfo sub)
                        {
                            folders++;
                            var child = ScanNode(sub.FullName, depth + 1);
                            size += child.SizeBytes;
                            files += child.FileCount;
                            folders += child.FolderCount;
                            if (depth < 3) directChildren.Add(child);
                        }
                        else if (entry is FileInfo fi)
                        {
                            files++;
                            long fSize = 0;
                            try { fSize = fi.Length; } catch { }
                            size += fSize;
                            if (depth < 2)
                            {
                                directChildren.Add(new FolderSizeNode
                                {
                                    Name = fi.Name,
                                    FullPath = fi.FullName,
                                    IsDirectory = false,
                                    SizeBytes = fSize,
                                    FileCount = 1
                                });
                            }
                        }
                    }

                    node.SizeBytes = size;
                    node.FileCount = files;
                    node.FolderCount = folders;

                    foreach (var child in directChildren.OrderByDescending(c => c.SizeBytes).Take(200))
                    {
                        child.PercentOfParent = size > 0 ? (double)child.SizeBytes / size * 100.0 : 0.0;
                        node.Children.Add(child);
                    }
                }
                catch
                {
                    skipped++;
                    return new FolderSizeNode
                    {
                        Name = node.Name,
                        FullPath = node.FullPath,
                        IsDirectory = true,
                        IsInaccessible = true
                    };
                }

                return node;
            }

            var root = ScanNode(rootPath, 0);
            root.PercentOfParent = 100.0;

            return new FolderSizeAnalysisResult
            {
                Root = root,
                SkippedFolders = skipped,
                WasCancelled = cancelled,
                Elapsed = sw.Elapsed
            };
        }, cancellationToken);
    }
}
