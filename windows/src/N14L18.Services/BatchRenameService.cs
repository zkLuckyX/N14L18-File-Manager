using System.Diagnostics;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;
using N14L18.Core.Validation;

namespace N14L18.Services;

/// <summary>
/// Batch rename preview generator with collision & invalid-name detection and safe two-phase apply
/// (handles circular swap renames cleanly).
/// </summary>
public sealed class BatchRenameService : IBatchRenameService
{
    public IReadOnlyList<BatchRenamePreviewItem> BuildPreview(IReadOnlyList<FileItem> items, BatchRenameOptions options)
    {
        var rawProposals = new List<(FileItem Item, string ProposedName, string ProposedPath)>();
        int num = options.StartNumber;
        int step = Math.Max(1, options.NumberStep);
        int padding = Math.Clamp(options.NumberPadding, 1, 8);

        foreach (var item in items)
        {
            string ext = item.IsDirectory ? string.Empty : item.Extension;
            string stem = item.IsDirectory || options.ApplyToExtension
                ? item.Name
                : (item.Name.StartsWith('.') && item.Name.LastIndexOf('.') == 0 ? item.Name : Path.GetFileNameWithoutExtension(item.Name));

            if (!string.IsNullOrEmpty(options.FindText))
            {
                stem = stem.Replace(
                    options.FindText,
                    options.ReplaceText ?? string.Empty,
                    options.CaseSensitiveReplace ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
            }

            string baseResult = $"{options.Prefix}{stem}{options.Suffix}";
            if (options.UseNumbering)
            {
                string pattern = string.IsNullOrWhiteSpace(options.NumberingPattern) ? "{name}_{num}" : options.NumberingPattern;
                string numStr = num.ToString().PadLeft(padding, '0');
                baseResult = pattern.Replace("{name}", baseResult, StringComparison.OrdinalIgnoreCase)
                                    .Replace("{num}", numStr, StringComparison.OrdinalIgnoreCase);
                num += step;
            }

            string proposedName = item.IsDirectory || options.ApplyToExtension ? baseResult : baseResult + ext;
            string parent = Path.GetDirectoryName(item.FullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? string.Empty;
            string proposedPath = Path.Combine(parent, proposedName);
            rawProposals.Add((item, proposedName, proposedPath));
        }

        // Detect duplicate destinations inside the batch
        var cmp = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var counts = new Dictionary<string, int>(cmp);
        var sourcePaths = new HashSet<string>(items.Select(i => i.FullPath), cmp);
        foreach (var p in rawProposals)
            counts[p.ProposedPath] = counts.GetValueOrDefault(p.ProposedPath) + 1;

        var results = new List<BatchRenamePreviewItem>(rawProposals.Count);
        foreach (var (item, proposedName, proposedPath) in rawProposals)
        {
            var (valid, err) = PathValidator.ValidateFileName(proposedName);
            bool hasError = !valid;
            string msg = err;

            if (!hasError && counts[proposedPath] > 1)
            {
                hasError = true;
                msg = "Duplicate target name in this batch.";
            }
            else if (!hasError && !string.Equals(item.FullPath, proposedPath, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
                     && !sourcePaths.Contains(proposedPath)
                     && (File.Exists(proposedPath) || Directory.Exists(proposedPath)))
            {
                hasError = true;
                msg = "An item with this name already exists on disk.";
            }

            results.Add(new BatchRenamePreviewItem
            {
                OriginalPath = item.FullPath,
                OriginalName = item.Name,
                ProposedName = proposedName,
                ProposedPath = proposedPath,
                IsDirectory = item.IsDirectory,
                HasError = hasError,
                ErrorMessage = msg
            });
        }

        return results;
    }

    public Task<FileOperationResult> ApplyAsync(IReadOnlyList<BatchRenamePreviewItem> previewItems, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            var toApply = previewItems.Where(p => p.HasChange).ToList();
            if (previewItems.Any(p => p.HasError))
            {
                return new FileOperationResult
                {
                    Kind = FileOperationKind.BatchRename,
                    Status = FileOperationStatus.Failed,
                    Errors = previewItems.Where(p => p.HasError)
                        .Select(p => new OperationItemError { Path = p.OriginalPath, Message = p.ErrorMessage }).ToList(),
                    SummaryMessage = "Resolve name conflicts or invalid names before applying.",
                    Elapsed = sw.Elapsed
                };
            }

            var errors = new List<OperationItemError>();
            var tempPairs = new List<(BatchRenamePreviewItem Item, string TempPath)>();
            var committedPairs = new List<(string Source, string Destination)>();
            var createdPaths = new List<string>();

            // Phase 1: move each changing item to a unique temp name in the same folder
            foreach (var item in toApply)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string dir = Path.GetDirectoryName(item.OriginalPath) ?? string.Empty;
                string tempPath = Path.Combine(dir, $".n14l18_br_{Guid.NewGuid():N}");
                try
                {
                    if (item.IsDirectory) Directory.Move(item.OriginalPath, tempPath);
                    else File.Move(item.OriginalPath, tempPath);
                    tempPairs.Add((item, tempPath));
                }
                catch (Exception ex)
                {
                    errors.Add(new OperationItemError { Path = item.OriginalPath, Message = FileOperationService.DescribeException(ex) });
                }
            }

            // Phase 2: move each temp item to its final target name
            foreach (var (item, tempPath) in tempPairs)
            {
                try
                {
                    if (item.IsDirectory) Directory.Move(tempPath, item.ProposedPath);
                    else File.Move(tempPath, item.ProposedPath);
                    committedPairs.Add((item.OriginalPath, item.ProposedPath));
                    createdPaths.Add(item.ProposedPath);
                }
                catch (Exception ex)
                {
                    // Roll back the failed item to its original name
                    try
                    {
                        if (item.IsDirectory) Directory.Move(tempPath, item.OriginalPath);
                        else File.Move(tempPath, item.OriginalPath);
                    }
                    catch { }
                    errors.Add(new OperationItemError { Path = item.ProposedPath, Message = FileOperationService.DescribeException(ex) });
                }
            }

            var status = errors.Count == 0
                ? FileOperationStatus.Completed
                : committedPairs.Count > 0 ? FileOperationStatus.CompletedWithErrors : FileOperationStatus.Failed;

            return new FileOperationResult
            {
                Kind = FileOperationKind.BatchRename,
                Status = status,
                SucceededCount = committedPairs.Count,
                Errors = errors,
                CreatedOrTargetPaths = createdPaths,
                MovedPairs = committedPairs,
                SummaryMessage = $"Renamed {committedPairs.Count} item(s)" + (errors.Count > 0 ? $" with {errors.Count} error(s)." : "."),
                Elapsed = sw.Elapsed
            };
        }, cancellationToken);
    }
}
