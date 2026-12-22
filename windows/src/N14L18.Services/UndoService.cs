using N14L18.Core;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.Services;

/// <summary>
/// Bounded in-memory undo/redo stack for safe reversible operations (rename, move, batch rename, recycle delete).
/// Never stores hidden file backups or claims undo for permanent deletes.
/// </summary>
public sealed class UndoService : IUndoService
{
    private readonly LinkedList<UndoRecord> _undoStack = new();
    private readonly Stack<UndoRecord> _redoStack = new();
    private readonly ILoggingService? _log;

    public UndoService(ILoggingService? log = null)
    {
        _log = log;
    }

    public event EventHandler? Changed;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public string? NextUndoDescription => _undoStack.Last?.Value.Description;
    public string? NextRedoDescription => _redoStack.Count > 0 ? _redoStack.Peek().Description : null;

    public void Record(UndoRecord record)
    {
        if (record.PathPairs.Count == 0) return;
        _undoStack.AddLast(record);
        while (_undoStack.Count > AppConstants.MaxUndoHistory)
            _undoStack.RemoveFirst();
        _redoStack.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public Task<(bool Success, string Message)> UndoAsync(IPlatformService platform, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (_undoStack.Last == null)
                return (false, "Nothing to undo.");

            UndoRecord record = _undoStack.Last.Value;
            _undoStack.RemoveLast();

            int succeeded = 0;
            var errors = new List<string>();

            try
            {
                if (record.Kind == UndoActionKind.DeleteToRecycleBin)
                {
                    foreach (var pair in record.PathPairs)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var res = platform.RestoreFromRecycleBin(pair.OriginalPath);
                        if (res.Success) succeeded++;
                        else errors.Add($"{Path.GetFileName(pair.OriginalPath)}: {res.Error}");
                    }
                }
                else
                {
                    // Reverse order so chained renames/moves unwind safely
                    for (int i = record.PathPairs.Count - 1; i >= 0; i--)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var (orig, curr) = record.PathPairs[i];
                        try
                        {
                            if (File.Exists(curr))
                            {
                                if (File.Exists(orig) || Directory.Exists(orig))
                                {
                                    errors.Add($"{Path.GetFileName(curr)}: target already exists.");
                                    continue;
                                }
                                File.Move(curr, orig);
                                succeeded++;
                            }
                            else if (Directory.Exists(curr))
                            {
                                if (File.Exists(orig) || Directory.Exists(orig))
                                {
                                    errors.Add($"{Path.GetFileName(curr)}: target already exists.");
                                    continue;
                                }
                                Directory.Move(curr, orig);
                                succeeded++;
                            }
                            else
                            {
                                errors.Add($"{Path.GetFileName(curr)}: item no longer exists.");
                            }
                        }
                        catch (Exception ex)
                        {
                            errors.Add($"{Path.GetFileName(curr)}: {ex.Message}");
                        }
                    }
                }

                if (succeeded > 0)
                {
                    _redoStack.Push(record);
                }

                Changed?.Invoke(this, EventArgs.Empty);
                string msg = errors.Count == 0
                    ? $"Undid: {record.Description}"
                    : $"Partially undid '{record.Description}' ({succeeded} succeeded, {errors.Count} failed): {string.Join("; ", errors.Take(3))}";
                return (errors.Count == 0 && succeeded > 0, msg);
            }
            catch (OperationCanceledException)
            {
                Changed?.Invoke(this, EventArgs.Empty);
                return (false, "Undo cancelled.");
            }
            catch (Exception ex)
            {
                _log?.Error("Undo failed.", ex);
                Changed?.Invoke(this, EventArgs.Empty);
                return (false, ex.Message);
            }
        }, cancellationToken);
    }

    public Task<(bool Success, string Message)> RedoAsync(IPlatformService platform, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (_redoStack.Count == 0)
                return (false, "Nothing to redo.");

            UndoRecord record = _redoStack.Pop();
            int succeeded = 0;
            var errors = new List<string>();

            try
            {
                if (record.Kind == UndoActionKind.DeleteToRecycleBin)
                {
                    foreach (var pair in record.PathPairs)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var res = platform.MoveToRecycleBin(pair.OriginalPath);
                        if (res.Success) succeeded++;
                        else errors.Add($"{Path.GetFileName(pair.OriginalPath)}: {res.Error}");
                    }
                }
                else
                {
                    foreach (var (orig, curr) in record.PathPairs)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        try
                        {
                            if (File.Exists(orig))
                            {
                                if (File.Exists(curr) || Directory.Exists(curr))
                                {
                                    errors.Add($"{Path.GetFileName(orig)}: target already exists.");
                                    continue;
                                }
                                File.Move(orig, curr);
                                succeeded++;
                            }
                            else if (Directory.Exists(orig))
                            {
                                if (File.Exists(curr) || Directory.Exists(curr))
                                {
                                    errors.Add($"{Path.GetFileName(orig)}: target already exists.");
                                    continue;
                                }
                                Directory.Move(orig, curr);
                                succeeded++;
                            }
                            else
                            {
                                errors.Add($"{Path.GetFileName(orig)}: item no longer exists.");
                            }
                        }
                        catch (Exception ex)
                        {
                            errors.Add($"{Path.GetFileName(orig)}: {ex.Message}");
                        }
                    }
                }

                if (succeeded > 0)
                {
                    _undoStack.AddLast(record);
                }

                Changed?.Invoke(this, EventArgs.Empty);
                string msg = errors.Count == 0
                    ? $"Redid: {record.Description}"
                    : $"Partially redid '{record.Description}' ({succeeded} succeeded, {errors.Count} failed): {string.Join("; ", errors.Take(3))}";
                return (errors.Count == 0 && succeeded > 0, msg);
            }
            catch (OperationCanceledException)
            {
                Changed?.Invoke(this, EventArgs.Empty);
                return (false, "Redo cancelled.");
            }
            catch (Exception ex)
            {
                _log?.Error("Redo failed.", ex);
                Changed?.Invoke(this, EventArgs.Empty);
                return (false, ex.Message);
            }
        }, cancellationToken);
    }
}
