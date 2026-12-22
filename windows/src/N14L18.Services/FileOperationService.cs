using System.Diagnostics;
using N14L18.Core;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;
using N14L18.Core.Validation;

namespace N14L18.Services;

/// <summary>
/// Background-safe file operations engine with streaming large-file copy, safe cross-volume move,
/// explicit conflict resolution, reparse-point loop protection, and partial-failure reporting.
/// </summary>
public sealed class FileOperationService : IFileOperationService
{
    private readonly ILoggingService? _log;

    public FileOperationService(ILoggingService? log = null)
    {
        _log = log;
    }

    public async Task<FileOperationResult> CopyAsync(
        IReadOnlyList<string> sources,
        string destinationDirectory,
        Func<FileConflictRequest, Task<FileConflictResponse>> conflictResolver,
        FileOperationProgress progress,
        bool followSymlinks = false,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteTransferAsync(sources, destinationDirectory, isMove: false, conflictResolver, progress, followSymlinks, cancellationToken);
    }

    public async Task<FileOperationResult> MoveAsync(
        IReadOnlyList<string> sources,
        string destinationDirectory,
        Func<FileConflictRequest, Task<FileConflictResponse>> conflictResolver,
        FileOperationProgress progress,
        bool followSymlinks = false,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteTransferAsync(sources, destinationDirectory, isMove: true, conflictResolver, progress, followSymlinks, cancellationToken);
    }

    private async Task<FileOperationResult> ExecuteTransferAsync(
        IReadOnlyList<string> sources,
        string destinationDirectory,
        bool isMove,
        Func<FileConflictRequest, Task<FileConflictResponse>> conflictResolver,
        FileOperationProgress progress,
        bool followSymlinks,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        progress.Status = FileOperationStatus.Running;
        var errors = new List<OperationItemError>();
        var targets = new List<string>();
        var movedPairs = new List<(string Source, string Destination)>();
        int succeeded = 0;
        int skipped = 0;
        long bytesTransferred = 0;
        bool cancelled = false;
        ConflictResolution? applyAllChoice = null;

        try
        {
            if (!Directory.Exists(destinationDirectory))
            {
                errors.Add(new OperationItemError { Path = destinationDirectory, Message = "Destination folder does not exist." });
                return Finish(isMove ? FileOperationKind.Move : FileOperationKind.Copy, FileOperationStatus.Failed, 0, 0, 0, false, errors, targets, movedPairs, sw.Elapsed, progress, "Destination folder not found.");
            }

            // Pre-scan workload for accurate item/byte progress
            var plan = await Task.Run(() => BuildWorkloadStats(sources, followSymlinks, cancellationToken), cancellationToken);
            progress.TotalItems = Math.Max(1, plan.TotalFiles + plan.TotalDirs);
            progress.TotalBytes = plan.TotalBytes;

            foreach (string rawSource in sources)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                try
                {
                    bool isDir = Directory.Exists(rawSource);
                    bool isFile = !isDir && File.Exists(rawSource);
                    if (!isDir && !isFile)
                    {
                        errors.Add(new OperationItemError { Path = rawSource, Message = "Item no longer exists." });
                        continue;
                    }

                    string name = Path.GetFileName(rawSource.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    string destPath = Path.Combine(destinationDirectory, name);

                    // Guard against moving/copying a folder into itself or a subfolder
                    if (isDir && PathValidator.IsSameOrSubdirectory(rawSource, destinationDirectory))
                    {
                        errors.Add(new OperationItemError
                        {
                            Path = rawSource,
                            Message = "Cannot copy or move a folder into itself or one of its subfolders."
                        });
                        continue;
                    }

                    // Moving an item into its own current parent directory is a no-op
                    if (isMove && PathValidator.AreSamePath(rawSource, destPath))
                    {
                        skipped++;
                        continue;
                    }

                    // Copying an item onto itself generates a unique copy name
                    if (!isMove && PathValidator.AreSamePath(rawSource, destPath))
                    {
                        destPath = PathValidator.GetUniqueDestinationPath(destPath);
                    }

                    if (isFile)
                    {
                        var fileRes = await TransferSingleFileAsync(
                            rawSource, destPath, isMove, conflictResolver,
                            () => applyAllChoice, c => applyAllChoice = c,
                            progress, bytes =>
                            {
                                bytesTransferred += bytes;
                                UpdateProgress(progress, bytesTransferred, sw.Elapsed);
                            }, cancellationToken);

                        if (fileRes.Cancelled) { cancelled = true; break; }
                        if (fileRes.Skipped) { skipped++; continue; }
                        if (fileRes.Error != null) { errors.Add(fileRes.Error); continue; }
                        succeeded++;
                        progress.ProcessedItems++;
                        targets.Add(fileRes.FinalPath);
                        if (isMove) movedPairs.Add((rawSource, fileRes.FinalPath));
                    }
                    else
                    {
                        // Same-volume folder move fast path when destination does not already exist
                        if (isMove && IsSameVolume(rawSource, destinationDirectory) && !Directory.Exists(destPath) && !File.Exists(destPath))
                        {
                            progress.CurrentItemName = name;
                            Directory.Move(rawSource, destPath);
                            succeeded++;
                            progress.ProcessedItems++;
                            targets.Add(destPath);
                            movedPairs.Add((rawSource, destPath));
                            UpdateProgress(progress, bytesTransferred, sw.Elapsed);
                            continue;
                        }

                        var dirRes = await TransferDirectoryRecursiveAsync(
                            rawSource, destPath, isMove, followSymlinks, conflictResolver,
                            () => applyAllChoice, c => applyAllChoice = c,
                            progress, bytes =>
                            {
                                bytesTransferred += bytes;
                                UpdateProgress(progress, bytesTransferred, sw.Elapsed);
                            }, errors, new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal), cancellationToken);

                        if (dirRes.Cancelled) { cancelled = true; break; }
                        succeeded += dirRes.Succeeded;
                        skipped += dirRes.Skipped;
                        if (!string.IsNullOrEmpty(dirRes.FinalRoot))
                        {
                            targets.Add(dirRes.FinalRoot);
                            if (isMove && dirRes.SourceDeleted) movedPairs.Add((rawSource, dirRes.FinalRoot));
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                    break;
                }
                catch (Exception ex)
                {
                    _log?.Error($"Operation failed on '{rawSource}'.", ex);
                    errors.Add(ToError(rawSource, ex));
                }
            }
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        catch (Exception ex)
        {
            _log?.Error("Unexpected file operation failure.", ex);
            errors.Add(ToError(destinationDirectory, ex));
        }

        FileOperationStatus finalStatus = cancelled
            ? FileOperationStatus.Cancelled
            : errors.Count == 0
                ? FileOperationStatus.Completed
                : succeeded > 0
                    ? FileOperationStatus.CompletedWithErrors
                    : FileOperationStatus.Failed;

        string summary = cancelled
            ? $"Cancelled after {succeeded} item(s). Completed files remain in the destination."
            : errors.Count == 0
                ? $"{(isMove ? "Moved" : "Copied")} {succeeded} item(s)" + (skipped > 0 ? $", skipped {skipped}." : ".")
                : $"{(isMove ? "Moved" : "Copied")} {succeeded} item(s) with {errors.Count} error(s)" + (skipped > 0 ? $", skipped {skipped}." : ".");

        return Finish(isMove ? FileOperationKind.Move : FileOperationKind.Copy, finalStatus, succeeded, skipped, bytesTransferred, cancelled, errors, targets, movedPairs, sw.Elapsed, progress, summary);
    }

    private async Task<(bool Cancelled, bool Skipped, string FinalPath, OperationItemError? Error)> TransferSingleFileAsync(
        string sourcePath,
        string initialDestPath,
        bool isMove,
        Func<FileConflictRequest, Task<FileConflictResponse>> conflictResolver,
        Func<ConflictResolution?> getApplyAll,
        Action<ConflictResolution?> setApplyAll,
        FileOperationProgress progress,
        Action<long> onBytesWritten,
        CancellationToken cancellationToken)
    {
        string destPath = initialDestPath;
        progress.CurrentItemName = Path.GetFileName(sourcePath);

        if (File.Exists(destPath) || Directory.Exists(destPath))
        {
            ConflictResolution choice = getApplyAll() ?? await ResolveConflictAsync(sourcePath, destPath, false, conflictResolver, setApplyAll);
            if (choice == ConflictResolution.Cancel) return (true, false, destPath, null);
            if (choice == ConflictResolution.Skip) return (false, true, destPath, null);
            if (choice == ConflictResolution.KeepBoth)
                destPath = PathValidator.GetUniqueDestinationPath(destPath);
            else if (choice == ConflictResolution.Replace && Directory.Exists(destPath))
                return (false, false, destPath, new OperationItemError { Path = destPath, Message = "Cannot replace a folder with a file." });
        }

        string? destDir = Path.GetDirectoryName(destPath);
        if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);

        var sourceInfo = new FileInfo(sourcePath);

        if (isMove && IsSameVolume(sourcePath, destPath))
        {
            try
            {
                bool replacing = File.Exists(destPath);
                long movedBytes = sourceInfo.Length;
                if (replacing) ClearReadOnlyIfNeeded(destPath);
                File.Move(sourcePath, destPath, overwrite: replacing);
                onBytesWritten(movedBytes);
                return (false, false, destPath, null);
            }
            catch (IOException)
            {
                // Fall back to safe copy-verify-delete below only for cross-device / move edge cases
            }
        }

        // Streamed copy with 1 MB buffer (never loads whole file into RAM)
        long expectedLength = sourceInfo.Length;
        string tempDest = destPath + $".n14l18tmp_{Guid.NewGuid():N}";
        bool replacingExisting = File.Exists(destPath);

        try
        {
            await using (var srcStream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, AppConstants.CopyBufferSize, useAsync: true))
            await using (var dstStream = new FileStream(tempDest, FileMode.CreateNew, FileAccess.Write, FileShare.None, AppConstants.CopyBufferSize, useAsync: true))
            {
                byte[] buffer = new byte[AppConstants.CopyBufferSize];
                int read;
                while ((read = await srcStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await dstStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    onBytesWritten(read);
                }
                await dstStream.FlushAsync(cancellationToken);
            }

            // Verify copied size matches source before committing/deleting source
            var tempInfo = new FileInfo(tempDest);
            if (tempInfo.Length != expectedLength)
                throw new IOException($"Copy verification failed: expected {expectedLength} bytes, wrote {tempInfo.Length} bytes.");

            // Preserve timestamps and basic attributes
            try { File.SetLastWriteTimeUtc(tempDest, sourceInfo.LastWriteTimeUtc); } catch { }
            try { File.SetCreationTimeUtc(tempDest, sourceInfo.CreationTimeUtc); } catch { }

            if (replacingExisting) ClearReadOnlyIfNeeded(destPath);
            File.Move(tempDest, destPath, overwrite: replacingExisting);

            try
            {
                FileAttributes preserved = sourceInfo.Attributes & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.Archive);
                if (preserved != 0) File.SetAttributes(destPath, preserved);
            }
            catch { }

            if (isMove)
            {
                ClearReadOnlyIfNeeded(sourcePath);
                File.Delete(sourcePath);
            }

            return (false, false, destPath, null);
        }
        catch (OperationCanceledException)
        {
            TryDeleteTemp(tempDest);
            return (true, false, destPath, null);
        }
        catch (Exception ex)
        {
            TryDeleteTemp(tempDest);
            return (false, false, destPath, ToError(sourcePath, ex));
        }
    }

    private async Task<(bool Cancelled, int Succeeded, int Skipped, string FinalRoot, bool SourceDeleted)> TransferDirectoryRecursiveAsync(
        string sourceDir,
        string initialDestDir,
        bool isMove,
        bool followSymlinks,
        Func<FileConflictRequest, Task<FileConflictResponse>> conflictResolver,
        Func<ConflictResolution?> getApplyAll,
        Action<ConflictResolution?> setApplyAll,
        FileOperationProgress progress,
        Action<long> onBytesWritten,
        List<OperationItemError> errors,
        HashSet<string> visitedDirs,
        CancellationToken cancellationToken)
    {
        string destDir = initialDestDir;
        var srcInfo = new DirectoryInfo(sourceDir);

        if (PathValidator.IsReparsePoint(srcInfo) && !followSymlinks)
        {
            errors.Add(new OperationItemError { Path = sourceDir, Message = "Skipped symbolic link / junction folder to prevent recursive cycles." });
            return (false, 0, 1, string.Empty, false);
        }

        string canonical = Path.GetFullPath(sourceDir);
        if (!visitedDirs.Add(canonical))
            return (false, 0, 1, string.Empty, false);

        if (File.Exists(destDir))
        {
            errors.Add(new OperationItemError { Path = destDir, Message = "A file with the same name already exists at the destination." });
            return (false, 0, 0, string.Empty, false);
        }

        if (Directory.Exists(destDir) && !PathValidator.AreSamePath(sourceDir, destDir))
        {
            ConflictResolution choice = getApplyAll() ?? await ResolveConflictAsync(sourceDir, destDir, true, conflictResolver, setApplyAll);
            if (choice == ConflictResolution.Cancel) return (true, 0, 0, string.Empty, false);
            if (choice == ConflictResolution.Skip) return (false, 0, 1, string.Empty, false);
            if (choice == ConflictResolution.KeepBoth)
                destDir = PathValidator.GetUniqueDestinationPath(destDir);
            // Replace on directory merges entries while prompting on colliding files inside.
        }

        Directory.CreateDirectory(destDir);
        int succeeded = 0;
        int skipped = 0;
        bool hadErrors = false;
        bool cancelled = false;

        try
        {
            foreach (FileSystemInfo entry in srcInfo.EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 }))
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                string targetChild = Path.Combine(destDir, entry.Name);
                if (entry is DirectoryInfo subDir)
                {
                    var subRes = await TransferDirectoryRecursiveAsync(
                        subDir.FullName, targetChild, isMove, followSymlinks, conflictResolver,
                        getApplyAll, setApplyAll, progress, onBytesWritten, errors, visitedDirs, cancellationToken);
                    succeeded += subRes.Succeeded;
                    skipped += subRes.Skipped;
                    if (subRes.Cancelled) { cancelled = true; break; }
                    if (!subRes.SourceDeleted && isMove) hadErrors = true;
                }
                else
                {
                    var fileRes = await TransferSingleFileAsync(
                        entry.FullName, targetChild, isMove, conflictResolver,
                        getApplyAll, setApplyAll, progress, onBytesWritten, cancellationToken);
                    if (fileRes.Cancelled) { cancelled = true; break; }
                    if (fileRes.Skipped) { skipped++; hadErrors = true; continue; }
                    if (fileRes.Error != null) { errors.Add(fileRes.Error); hadErrors = true; continue; }
                    succeeded++;
                    progress.ProcessedItems++;
                }
            }
        }
        catch (Exception ex)
        {
            errors.Add(ToError(sourceDir, ex));
            hadErrors = true;
        }

        bool sourceDeleted = false;
        if (isMove && !cancelled && !hadErrors)
        {
            try
            {
                // Only remove the source folder if it is now completely empty
                if (!Directory.EnumerateFileSystemEntries(sourceDir).Any())
                {
                    Directory.Delete(sourceDir, recursive: false);
                    sourceDeleted = true;
                }
            }
            catch (Exception ex)
            {
                errors.Add(ToError(sourceDir, ex));
            }
        }

        progress.ProcessedItems++;
        return (cancelled, succeeded, skipped, destDir, sourceDeleted);
    }

    public Task<FileOperationResult> RenameAsync(string sourcePath, string newName, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            var (valid, validationError) = PathValidator.ValidateFileName(newName);
            if (!valid)
            {
                return SimpleFail(FileOperationKind.Rename, sourcePath, validationError, sw.Elapsed);
            }

            try
            {
                bool isDir = Directory.Exists(sourcePath);
                bool isFile = !isDir && File.Exists(sourcePath);
                if (!isDir && !isFile)
                    return SimpleFail(FileOperationKind.Rename, sourcePath, "Item no longer exists.", sw.Elapsed);

                string parent = Path.GetDirectoryName(sourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                    ?? throw new IOException("Cannot determine parent directory.");
                string targetPath = Path.Combine(parent, newName);

                string currentName = Path.GetFileName(sourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.Equals(currentName, newName, StringComparison.Ordinal))
                {
                    return new FileOperationResult
                    {
                        Kind = FileOperationKind.Rename,
                        Status = FileOperationStatus.Completed,
                        SucceededCount = 0,
                        CreatedOrTargetPaths = [sourcePath],
                        SummaryMessage = "Name unchanged.",
                        Elapsed = sw.Elapsed
                    };
                }

                // Case-only rename on Windows/case-insensitive FS needs a two-step rename
                bool isCaseOnlyChange = string.Equals(sourcePath, targetPath, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(sourcePath, targetPath, StringComparison.Ordinal);

                if (!isCaseOnlyChange && (File.Exists(targetPath) || Directory.Exists(targetPath)))
                {
                    return SimpleFail(FileOperationKind.Rename, targetPath, $"An item named '{newName}' already exists in this folder.", sw.Elapsed);
                }

                if (isCaseOnlyChange)
                {
                    string tempPath = Path.Combine(parent, $".n14l18_ren_{Guid.NewGuid():N}");
                    if (isDir)
                    {
                        Directory.Move(sourcePath, tempPath);
                        Directory.Move(tempPath, targetPath);
                    }
                    else
                    {
                        File.Move(sourcePath, tempPath);
                        File.Move(tempPath, targetPath);
                    }
                }
                else
                {
                    if (isDir) Directory.Move(sourcePath, targetPath);
                    else File.Move(sourcePath, targetPath);
                }

                return new FileOperationResult
                {
                    Kind = FileOperationKind.Rename,
                    Status = FileOperationStatus.Completed,
                    SucceededCount = 1,
                    CreatedOrTargetPaths = [targetPath],
                    MovedPairs = [(sourcePath, targetPath)],
                    SummaryMessage = $"Renamed to '{newName}'.",
                    Elapsed = sw.Elapsed
                };
            }
            catch (Exception ex)
            {
                _log?.Error($"Rename failed for '{sourcePath}'.", ex);
                return SimpleFail(FileOperationKind.Rename, sourcePath, DescribeException(ex), sw.Elapsed, ex.ToString());
            }
        }, cancellationToken);
    }

    public Task<FileOperationResult> CreateFolderAsync(string parentDirectory, string name, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            var (valid, validationError) = PathValidator.ValidateFileName(name);
            if (!valid) return SimpleFail(FileOperationKind.CreateFolder, parentDirectory, validationError, sw.Elapsed);

            try
            {
                string target = Path.Combine(parentDirectory, name);
                if (File.Exists(target) || Directory.Exists(target))
                    return SimpleFail(FileOperationKind.CreateFolder, target, $"An item named '{name}' already exists.", sw.Elapsed);

                Directory.CreateDirectory(target);
                return new FileOperationResult
                {
                    Kind = FileOperationKind.CreateFolder,
                    Status = FileOperationStatus.Completed,
                    SucceededCount = 1,
                    CreatedOrTargetPaths = [target],
                    SummaryMessage = $"Created folder '{name}'.",
                    Elapsed = sw.Elapsed
                };
            }
            catch (Exception ex)
            {
                _log?.Error($"CreateFolder failed in '{parentDirectory}'.", ex);
                return SimpleFail(FileOperationKind.CreateFolder, parentDirectory, DescribeException(ex), sw.Elapsed, ex.ToString());
            }
        }, cancellationToken);
    }

    public Task<FileOperationResult> CreateTextFileAsync(string parentDirectory, string name, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            var (valid, validationError) = PathValidator.ValidateFileName(name);
            if (!valid) return SimpleFail(FileOperationKind.CreateFile, parentDirectory, validationError, sw.Elapsed);

            try
            {
                string target = Path.Combine(parentDirectory, name);
                if (File.Exists(target) || Directory.Exists(target))
                    return SimpleFail(FileOperationKind.CreateFile, target, $"An item named '{name}' already exists.", sw.Elapsed);

                using (var fs = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { }

                return new FileOperationResult
                {
                    Kind = FileOperationKind.CreateFile,
                    Status = FileOperationStatus.Completed,
                    SucceededCount = 1,
                    CreatedOrTargetPaths = [target],
                    SummaryMessage = $"Created file '{name}'.",
                    Elapsed = sw.Elapsed
                };
            }
            catch (Exception ex)
            {
                _log?.Error($"CreateTextFile failed in '{parentDirectory}'.", ex);
                return SimpleFail(FileOperationKind.CreateFile, parentDirectory, DescribeException(ex), sw.Elapsed, ex.ToString());
            }
        }, cancellationToken);
    }

    public Task<FileOperationResult> PermanentDeleteAsync(
        IReadOnlyList<string> paths,
        FileOperationProgress progress,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            progress.Status = FileOperationStatus.Running;
            progress.TotalItems = Math.Max(1, paths.Count);
            int succeeded = 0;
            bool cancelled = false;
            var errors = new List<OperationItemError>();

            foreach (string path in paths)
            {
                if (cancellationToken.IsCancellationRequested) { cancelled = true; break; }
                progress.CurrentItemName = Path.GetFileName(path);
                try
                {
                    if (Directory.Exists(path))
                    {
                        ClearReadOnlyRecursive(path);
                        Directory.Delete(path, recursive: true);
                        succeeded++;
                    }
                    else if (File.Exists(path))
                    {
                        ClearReadOnlyIfNeeded(path);
                        File.Delete(path);
                        succeeded++;
                    }
                    else
                    {
                        errors.Add(new OperationItemError { Path = path, Message = "Item no longer exists." });
                    }
                }
                catch (Exception ex)
                {
                    _log?.Error($"Permanent delete failed for '{path}'.", ex);
                    errors.Add(ToError(path, ex));
                }

                progress.ProcessedItems++;
                progress.PercentComplete = (double)progress.ProcessedItems / progress.TotalItems * 100.0;
                progress.Elapsed = sw.Elapsed;
            }

            var status = cancelled ? FileOperationStatus.Cancelled : errors.Count == 0 ? FileOperationStatus.Completed : succeeded > 0 ? FileOperationStatus.CompletedWithErrors : FileOperationStatus.Failed;
            string msg = cancelled
                ? $"Permanent delete cancelled after {succeeded} item(s)."
                : $"Permanently deleted {succeeded} item(s)" + (errors.Count > 0 ? $" with {errors.Count} error(s)." : ".");
            return Finish(FileOperationKind.PermanentDelete, status, succeeded, 0, 0, cancelled, errors, new(), new(), sw.Elapsed, progress, msg);
        }, cancellationToken);
    }

    public Task<FileOperationResult> DeleteToRecycleBinAsync(
        IReadOnlyList<string> paths,
        IPlatformService platform,
        FileOperationProgress progress,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            progress.Status = FileOperationStatus.Running;
            progress.TotalItems = Math.Max(1, paths.Count);
            int succeeded = 0;
            bool cancelled = false;
            var errors = new List<OperationItemError>();
            var deleted = new List<string>();

            foreach (string path in paths)
            {
                if (cancellationToken.IsCancellationRequested) { cancelled = true; break; }
                progress.CurrentItemName = Path.GetFileName(path);

                var (ok, err) = platform.MoveToRecycleBin(path);
                if (ok)
                {
                    succeeded++;
                    deleted.Add(path);
                }
                else
                {
                    errors.Add(new OperationItemError { Path = path, Message = string.IsNullOrWhiteSpace(err) ? "Could not move item to Recycle Bin." : err });
                }

                progress.ProcessedItems++;
                progress.PercentComplete = (double)progress.ProcessedItems / progress.TotalItems * 100.0;
                progress.Elapsed = sw.Elapsed;
            }

            var status = cancelled ? FileOperationStatus.Cancelled : errors.Count == 0 ? FileOperationStatus.Completed : succeeded > 0 ? FileOperationStatus.CompletedWithErrors : FileOperationStatus.Failed;
            string msg = cancelled
                ? $"Delete cancelled after moving {succeeded} item(s) to Recycle Bin."
                : $"Moved {succeeded} item(s) to Recycle Bin" + (errors.Count > 0 ? $" with {errors.Count} error(s)." : ".");
            return Finish(FileOperationKind.DeleteToRecycleBin, status, succeeded, 0, 0, cancelled, errors, deleted, new(), sw.Elapsed, progress, msg);
        }, cancellationToken);
    }

    private static async Task<ConflictResolution> ResolveConflictAsync(
        string sourcePath,
        string destPath,
        bool isDir,
        Func<FileConflictRequest, Task<FileConflictResponse>> conflictResolver,
        Action<ConflictResolution?> setApplyAll)
    {
        long srcSize = 0, dstSize = 0;
        DateTime? srcMod = null, dstMod = null;
        try
        {
            if (!isDir && File.Exists(sourcePath)) { var fi = new FileInfo(sourcePath); srcSize = fi.Length; srcMod = fi.LastWriteTime; }
            else if (isDir && Directory.Exists(sourcePath)) srcMod = Directory.GetLastWriteTime(sourcePath);
            if (!isDir && File.Exists(destPath)) { var fi = new FileInfo(destPath); dstSize = fi.Length; dstMod = fi.LastWriteTime; }
            else if (isDir && Directory.Exists(destPath)) dstMod = Directory.GetLastWriteTime(destPath);
        }
        catch { }

        var req = new FileConflictRequest
        {
            SourcePath = sourcePath,
            DestinationPath = destPath,
            IsDirectory = isDir,
            SourceSize = srcSize,
            SourceModified = srcMod,
            DestinationSize = dstSize,
            DestinationModified = dstMod,
            SuggestedKeepBothPath = PathValidator.GetUniqueDestinationPath(destPath)
        };

        var response = await conflictResolver(req);
        if (response.ApplyToAll && response.Resolution != ConflictResolution.Cancel)
            setApplyAll(response.Resolution);
        return response.Resolution;
    }

    private static (int TotalFiles, int TotalDirs, long TotalBytes) BuildWorkloadStats(
        IReadOnlyList<string> sources,
        bool followSymlinks,
        CancellationToken ct)
    {
        int files = 0, dirs = 0;
        long bytes = 0;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>();

        foreach (string src in sources)
        {
            ct.ThrowIfCancellationRequested();
            if (Directory.Exists(src)) stack.Push(src);
            else if (File.Exists(src))
            {
                files++;
                try { bytes += new FileInfo(src).Length; } catch { }
            }
        }

        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            string cur = stack.Pop();
            if (!visited.Add(Path.GetFullPath(cur))) continue;
            dirs++;

            try
            {
                var di = new DirectoryInfo(cur);
                if (PathValidator.IsReparsePoint(di) && !followSymlinks) continue;
                foreach (var entry in di.EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 }))
                {
                    ct.ThrowIfCancellationRequested();
                    if (entry is DirectoryInfo sub)
                    {
                        if (!PathValidator.IsReparsePoint(sub) || followSymlinks)
                            stack.Push(sub.FullName);
                    }
                    else if (entry is FileInfo fi)
                    {
                        files++;
                        try { bytes += fi.Length; } catch { }
                    }
                }
            }
            catch { }
        }

        return (files, dirs, bytes);
    }

    private static bool IsSameVolume(string pathA, string pathB)
    {
        try
        {
            string? rootA = Path.GetPathRoot(Path.GetFullPath(pathA));
            string? rootB = Path.GetPathRoot(Path.GetFullPath(pathB));
            if (string.IsNullOrEmpty(rootA) || string.IsNullOrEmpty(rootB)) return false;
            return string.Equals(rootA, rootB, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    private static void UpdateProgress(FileOperationProgress p, long bytesTransferred, TimeSpan elapsed)
    {
        p.ProcessedBytes = bytesTransferred;
        p.Elapsed = elapsed;
        if (p.TotalBytes > 0)
            p.PercentComplete = Math.Min(99.9, (double)bytesTransferred / p.TotalBytes * 100.0);
        else if (p.TotalItems > 0)
            p.PercentComplete = Math.Min(99.9, (double)p.ProcessedItems / p.TotalItems * 100.0);
    }

    private static FileOperationResult Finish(
        FileOperationKind kind,
        FileOperationStatus status,
        int succeeded,
        int skipped,
        long bytes,
        bool cancelled,
        List<OperationItemError> errors,
        List<string> targets,
        List<(string Source, string Destination)> movedPairs,
        TimeSpan elapsed,
        FileOperationProgress progress,
        string summary)
    {
        progress.Elapsed = elapsed;
        progress.Summary = summary;
        progress.Errors.Clear();
        progress.Errors.AddRange(errors);
        // Only show 100% when completed cleanly.
        if (status == FileOperationStatus.Completed) progress.PercentComplete = 100.0;
        progress.Status = status;

        return new FileOperationResult
        {
            Kind = kind,
            Status = status,
            SucceededCount = succeeded,
            SkippedCount = skipped,
            BytesTransferred = bytes,
            WasCancelled = cancelled,
            Errors = errors,
            CreatedOrTargetPaths = targets,
            MovedPairs = movedPairs,
            SummaryMessage = summary,
            Elapsed = elapsed
        };
    }

    private static FileOperationResult SimpleFail(FileOperationKind kind, string path, string message, TimeSpan elapsed, string? tech = null) => new()
    {
        Kind = kind,
        Status = FileOperationStatus.Failed,
        Errors = [new OperationItemError { Path = path, Message = message, TechnicalDetails = tech }],
        SummaryMessage = message,
        Elapsed = elapsed
    };

    private static void ClearReadOnlyIfNeeded(string path)
    {
        try
        {
            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
        }
        catch { }
    }

    private static void ClearReadOnlyRecursive(string dir)
    {
        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(dir, "*", SearchOption.AllDirectories))
            {
                ClearReadOnlyIfNeeded(entry);
            }
            ClearReadOnlyIfNeeded(dir);
        }
        catch { }
    }

    private static void TryDeleteTemp(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static OperationItemError ToError(string path, Exception ex) => new()
    {
        Path = path,
        Message = DescribeException(ex),
        TechnicalDetails = $"{ex.GetType().FullName}: {ex.Message}"
    };

    public static string DescribeException(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "Access denied. Check your permissions for this item.",
        FileNotFoundException => "The file could not be found.",
        DirectoryNotFoundException => "The folder could not be found.",
        PathTooLongException => "The path is too long for Windows to access.",
        IOException io when io.HResult == unchecked((int)0x80070070) => "There is not enough space on the destination disk.",
        IOException io when io.HResult == unchecked((int)0x80070020) => "The file is currently in use by another program.",
        IOException io => io.Message,
        _ => ex.Message
    };
}
