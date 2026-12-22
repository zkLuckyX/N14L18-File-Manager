using System.Diagnostics;
using System.IO.Compression;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;
using N14L18.Core.Validation;

namespace N14L18.Services;

/// <summary>
/// Offline ZIP archive service with strict Zip Slip / path-traversal protection and conflict resolution.
/// Other archive formats (7z/RAR) are intentionally not claimed unless bundled offline.
/// </summary>
public sealed class ArchiveService : IArchiveService
{
    private readonly ILoggingService? _log;

    public ArchiveService(ILoggingService? log = null)
    {
        _log = log;
    }

    public Task<IReadOnlyList<ArchiveEntrySummary>> ListZipEntriesAsync(string zipPath, CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<ArchiveEntrySummary>>(() =>
        {
            using var archive = ZipFile.OpenRead(zipPath);
            var list = new List<ArchiveEntrySummary>(archive.Entries.Count);
            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool isDir = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');
                list.Add(new ArchiveEntrySummary
                {
                    FullName = entry.FullName,
                    UncompressedSize = entry.Length,
                    CompressedSize = entry.CompressedLength,
                    IsDirectory = isDir
                });
            }
            return list;
        }, cancellationToken);
    }

    public Task<FileOperationResult> CreateZipAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationZipPath,
        FileOperationProgress progress,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            progress.Status = FileOperationStatus.Running;
            var errors = new List<OperationItemError>();
            int succeeded = 0;
            bool cancelled = false;

            string tempZip = destinationZipPath + $".n14l18tmp_{Guid.NewGuid():N}";
            try
            {
                var filesToAdd = new List<(string DiskPath, string EntryName)>();
                foreach (string src in sourcePaths)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (File.Exists(src))
                    {
                        filesToAdd.Add((src, Path.GetFileName(src)));
                    }
                    else if (Directory.Exists(src))
                    {
                        string rootName = Path.GetFileName(src.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                        var visited = new HashSet<string>(StringComparer.Ordinal);
                        CollectDirectoryFiles(src, rootName, filesToAdd, visited, cancellationToken);
                    }
                    else
                    {
                        errors.Add(new OperationItemError { Path = src, Message = "Source item not found." });
                    }
                }

                progress.TotalItems = Math.Max(1, filesToAdd.Count);
                string? destDir = Path.GetDirectoryName(destinationZipPath);
                if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);

                using (var fs = new FileStream(tempZip, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var archive = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    foreach (var (diskPath, entryName) in filesToAdd)
                    {
                        if (cancellationToken.IsCancellationRequested) { cancelled = true; break; }
                        progress.CurrentItemName = entryName;
                        try
                        {
                            // Prevent adding the output zip into itself
                            if (PathValidator.AreSamePath(diskPath, destinationZipPath)) continue;
                            archive.CreateEntryFromFile(diskPath, entryName.Replace('\\', '/'), CompressionLevel.Optimal);
                            succeeded++;
                        }
                        catch (Exception ex)
                        {
                            errors.Add(new OperationItemError { Path = diskPath, Message = FileOperationService.DescribeException(ex) });
                        }
                        progress.ProcessedItems++;
                        progress.PercentComplete = Math.Min(99.9, (double)progress.ProcessedItems / progress.TotalItems * 100.0);
                        progress.Elapsed = sw.Elapsed;
                    }
                }

                if (cancelled)
                {
                    TryDelete(tempZip);
                }
                else
                {
                    if (File.Exists(destinationZipPath))
                        destinationZipPath = PathValidator.GetUniqueDestinationPath(destinationZipPath);
                    File.Move(tempZip, destinationZipPath);
                }
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                TryDelete(tempZip);
            }
            catch (Exception ex)
            {
                _log?.Error($"CreateZip failed for '{destinationZipPath}'.", ex);
                TryDelete(tempZip);
                errors.Add(new OperationItemError { Path = destinationZipPath, Message = FileOperationService.DescribeException(ex) });
            }

            var status = cancelled ? FileOperationStatus.Cancelled : errors.Count == 0 ? FileOperationStatus.Completed : succeeded > 0 ? FileOperationStatus.CompletedWithErrors : FileOperationStatus.Failed;
            if (status == FileOperationStatus.Completed) progress.PercentComplete = 100.0;
            progress.Elapsed = sw.Elapsed;
            progress.Status = status;
            progress.Summary = cancelled
                ? "ZIP creation cancelled."
                : $"Created ZIP with {succeeded} file(s)" + (errors.Count > 0 ? $" ({errors.Count} error(s))." : ".");

            return new FileOperationResult
            {
                Kind = FileOperationKind.CreateZip,
                Status = status,
                SucceededCount = succeeded,
                WasCancelled = cancelled,
                Errors = errors,
                CreatedOrTargetPaths = cancelled ? new() : [destinationZipPath],
                SummaryMessage = progress.Summary,
                Elapsed = sw.Elapsed
            };
        }, cancellationToken);
    }

    public async Task<FileOperationResult> ExtractZipAsync(
        string zipPath,
        string destinationDirectory,
        Func<FileConflictRequest, Task<FileConflictResponse>> conflictResolver,
        FileOperationProgress progress,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        progress.Status = FileOperationStatus.Running;
        var errors = new List<OperationItemError>();
        int succeeded = 0;
        int skipped = 0;
        bool cancelled = false;
        ConflictResolution? applyAll = null;

        try
        {
            Directory.CreateDirectory(destinationDirectory);
            using var archive = ZipFile.OpenRead(zipPath);
            progress.TotalItems = Math.Max(1, archive.Entries.Count);

            foreach (var entry in archive.Entries)
            {
                if (cancellationToken.IsCancellationRequested) { cancelled = true; break; }
                progress.CurrentItemName = entry.FullName;

                // Zip Slip / path-traversal protection
                string? safeTarget = PathValidator.SanitizeArchiveEntryRelativePath(destinationDirectory, entry.FullName);
                if (safeTarget == null)
                {
                    errors.Add(new OperationItemError
                    {
                        Path = entry.FullName,
                        Message = "Blocked unsafe archive entry path (potential path traversal)."
                    });
                    progress.ProcessedItems++;
                    continue;
                }

                bool isDir = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');
                if (isDir)
                {
                    Directory.CreateDirectory(safeTarget);
                    progress.ProcessedItems++;
                    continue;
                }

                string targetPath = safeTarget;
                if (File.Exists(targetPath))
                {
                    ConflictResolution choice;
                    if (applyAll.HasValue)
                    {
                        choice = applyAll.Value;
                    }
                    else
                    {
                        var existingInfo = new FileInfo(targetPath);
                        var resp = await conflictResolver(new FileConflictRequest
                        {
                            SourcePath = $"{Path.GetFileName(zipPath)}:{entry.FullName}",
                            DestinationPath = targetPath,
                            IsDirectory = false,
                            SourceSize = entry.Length,
                            SourceModified = entry.LastWriteTime.LocalDateTime,
                            DestinationSize = existingInfo.Length,
                            DestinationModified = existingInfo.LastWriteTime,
                            SuggestedKeepBothPath = PathValidator.GetUniqueDestinationPath(targetPath)
                        });
                        choice = resp.Resolution;
                        if (resp.ApplyToAll && choice != ConflictResolution.Cancel) applyAll = choice;
                    }

                    if (choice == ConflictResolution.Cancel) { cancelled = true; break; }
                    if (choice == ConflictResolution.Skip) { skipped++; progress.ProcessedItems++; continue; }
                    if (choice == ConflictResolution.KeepBoth) targetPath = PathValidator.GetUniqueDestinationPath(targetPath);
                }

                try
                {
                    string? parent = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                    await using (var src = entry.Open())
                    await using (var dst = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        await src.CopyToAsync(dst, cancellationToken);
                    }
                    succeeded++;
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                    break;
                }
                catch (Exception ex)
                {
                    errors.Add(new OperationItemError { Path = entry.FullName, Message = FileOperationService.DescribeException(ex) });
                }

                progress.ProcessedItems++;
                progress.PercentComplete = Math.Min(99.9, (double)progress.ProcessedItems / progress.TotalItems * 100.0);
                progress.Elapsed = sw.Elapsed;
            }
        }
        catch (InvalidDataException ex)
        {
            errors.Add(new OperationItemError { Path = zipPath, Message = "The ZIP archive appears corrupted or invalid.", TechnicalDetails = ex.Message });
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        catch (Exception ex)
        {
            _log?.Error($"ExtractZip failed for '{zipPath}'.", ex);
            errors.Add(new OperationItemError { Path = zipPath, Message = FileOperationService.DescribeException(ex) });
        }

        var status = cancelled ? FileOperationStatus.Cancelled : errors.Count == 0 ? FileOperationStatus.Completed : succeeded > 0 ? FileOperationStatus.CompletedWithErrors : FileOperationStatus.Failed;
        if (status == FileOperationStatus.Completed) progress.PercentComplete = 100.0;
        progress.Elapsed = sw.Elapsed;
        progress.Status = status;
        progress.Summary = cancelled
            ? $"Extraction cancelled after {succeeded} file(s)."
            : $"Extracted {succeeded} file(s)" + (skipped > 0 ? $", skipped {skipped}" : "") + (errors.Count > 0 ? $", {errors.Count} error(s)." : ".");

        return new FileOperationResult
        {
            Kind = FileOperationKind.ExtractZip,
            Status = status,
            SucceededCount = succeeded,
            SkippedCount = skipped,
            WasCancelled = cancelled,
            Errors = errors,
            CreatedOrTargetPaths = [destinationDirectory],
            SummaryMessage = progress.Summary,
            Elapsed = sw.Elapsed
        };
    }

    private static void CollectDirectoryFiles(string dirPath, string prefix, List<(string, string)> results, HashSet<string> visited, CancellationToken ct)
    {
        if (!visited.Add(Path.GetFullPath(dirPath))) return;
        var di = new DirectoryInfo(dirPath);
        if (PathValidator.IsReparsePoint(di)) return;

        foreach (var entry in di.EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 }))
        {
            ct.ThrowIfCancellationRequested();
            string rel = string.IsNullOrEmpty(prefix) ? entry.Name : $"{prefix}/{entry.Name}";
            if (entry is DirectoryInfo sub)
            {
                CollectDirectoryFiles(sub.FullName, rel, results, visited, ct);
            }
            else
            {
                results.Add((entry.FullName, rel));
            }
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
