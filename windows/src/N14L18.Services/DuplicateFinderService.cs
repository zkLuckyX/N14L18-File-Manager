using System.Collections.Concurrent;
using System.Security.Cryptography;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;
using N14L18.Core.Validation;

namespace N14L18.Services;

/// <summary>
/// Two-stage duplicate file finder: groups by exact byte size, then confirms matches with SHA-256.
/// Never deletes files automatically.
/// </summary>
public sealed class DuplicateFinderService : IDuplicateFinderService
{
    public async Task<IReadOnlyList<DuplicateGroup>> FindDuplicatesAsync(
        string rootPath,
        bool includeHidden,
        bool followSymlinks,
        IProgress<DuplicateScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(rootPath))
            return Array.Empty<DuplicateGroup>();

        int enumerated = 0;
        int skipped = 0;
        var sizeBuckets = new Dictionary<long, List<FileInfo>>();

        await Task.Run(() =>
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var stack = new Stack<string>();
            stack.Push(Path.GetFullPath(rootPath));

            while (stack.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string dir = stack.Pop();
                if (!visited.Add(dir)) continue;

                try
                {
                    var di = new DirectoryInfo(dir);
                    if (visited.Count > 1 && PathValidator.IsReparsePoint(di) && !followSymlinks) { skipped++; continue; }

                    foreach (var entry in di.EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 }))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        FileAttributes attrs;
                        try { attrs = entry.Attributes; } catch { skipped++; continue; }
                        bool isHidden = (attrs & FileAttributes.Hidden) != 0 || (!OperatingSystem.IsWindows() && entry.Name.StartsWith('.'));
                        if (isHidden && !includeHidden) continue;

                        if (entry is DirectoryInfo sub)
                        {
                            if (!PathValidator.IsReparsePoint(sub) || followSymlinks) stack.Push(sub.FullName);
                        }
                        else if (entry is FileInfo fi)
                        {
                            enumerated++;
                            try
                            {
                                long len = fi.Length;
                                if (len == 0) continue; // Ignore empty 0-byte placeholders
                                if (!sizeBuckets.TryGetValue(len, out var list))
                                {
                                    list = new List<FileInfo>();
                                    sizeBuckets[len] = list;
                                }
                                list.Add(fi);
                            }
                            catch { skipped++; }
                        }
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    skipped++;
                }
            }
        }, cancellationToken);

        var candidates = sizeBuckets.Where(kv => kv.Value.Count >= 2).SelectMany(kv => kv.Value).ToList();
        int candidateGroups = sizeBuckets.Count(kv => kv.Value.Count >= 2);
        int hashed = 0;
        var hashBuckets = new ConcurrentDictionary<string, ConcurrentBag<FileInfo>>(StringComparer.Ordinal);

        // Limit hashing concurrency to avoid saturating disk or CPU
        int maxConcurrency = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        using var semaphore = new SemaphoreSlim(maxConcurrency);

        var tasks = candidates.Select(async fi =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                string hash = await ComputeSha256Async(fi.FullName, cancellationToken);
                string key = $"{fi.Length}:{hash}";
                hashBuckets.GetOrAdd(key, _ => new ConcurrentBag<FileInfo>()).Add(fi);
                int done = Interlocked.Increment(ref hashed);
                progress?.Report(new DuplicateScanProgress
                {
                    FilesEnumerated = enumerated,
                    CandidateGroups = candidateGroups,
                    FilesHashed = done,
                    TotalFilesToHash = candidates.Count,
                    SkippedItems = skipped,
                    CurrentFile = fi.Name
                });
            }
            catch (OperationCanceledException) { throw; }
            catch
            {
                Interlocked.Increment(ref skipped);
            }
            finally
            {
                semaphore.Release();
            }
        });

        try
        {
            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException)
        {
            progress?.Report(new DuplicateScanProgress
            {
                FilesEnumerated = enumerated,
                CandidateGroups = candidateGroups,
                FilesHashed = hashed,
                TotalFilesToHash = candidates.Count,
                SkippedItems = skipped,
                IsComplete = true,
                WasCancelled = true
            });
            throw;
        }

        var groups = new List<DuplicateGroup>();
        foreach (var (key, bag) in hashBuckets)
        {
            var files = bag.OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase).ToList();
            if (files.Count < 2) continue;
            string hashHex = key[(key.IndexOf(':') + 1)..];
            var group = new DuplicateGroup
            {
                HashHex = hashHex,
                SizeBytes = files[0].Length
            };
            foreach (var f in files)
            {
                group.Files.Add(new DuplicateFileEntry
                {
                    FullPath = f.FullName,
                    Name = f.Name,
                    FolderPath = f.DirectoryName ?? string.Empty,
                    SizeBytes = f.Length,
                    DateModified = f.LastWriteTime,
                    IsSelectedForRemoval = false // Never auto-select/delete
                });
            }
            groups.Add(group);
        }

        progress?.Report(new DuplicateScanProgress
        {
            FilesEnumerated = enumerated,
            CandidateGroups = candidateGroups,
            FilesHashed = hashed,
            TotalFilesToHash = candidates.Count,
            SkippedItems = skipped,
            IsComplete = true
        });

        return groups.OrderByDescending(g => g.WastedBytes).ToList();
    }

    private static async Task<string> ComputeSha256Async(string filePath, CancellationToken ct)
    {
        await using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 256 * 1024, useAsync: true);
        byte[] hash = await SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexString(hash);
    }
}
