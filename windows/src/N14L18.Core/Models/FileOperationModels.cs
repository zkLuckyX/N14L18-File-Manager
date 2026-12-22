using N14L18.Core.Mvvm;

namespace N14L18.Core.Models;

public sealed class FileConflictRequest
{
    public required string SourcePath { get; init; }
    public required string DestinationPath { get; init; }
    public required bool IsDirectory { get; init; }
    public long SourceSize { get; init; }
    public DateTime? SourceModified { get; init; }
    public long DestinationSize { get; init; }
    public DateTime? DestinationModified { get; init; }
    public string SuggestedKeepBothPath { get; init; } = string.Empty;
}

public sealed record FileConflictResponse(ConflictResolution Resolution, bool ApplyToAll);

public sealed class OperationItemError
{
    public required string Path { get; init; }
    public required string Message { get; init; }
    public string? TechnicalDetails { get; init; }
}

public sealed class FileOperationProgress : ObservableObject
{
    private FileOperationStatus _status = FileOperationStatus.Pending;
    private string _currentItemName = string.Empty;
    private int _processedItems;
    private int _totalItems;
    private long _processedBytes;
    private long _totalBytes;
    private double _percentComplete;
    private TimeSpan _elapsed;
    private string _summary = string.Empty;
    private CancellationTokenSource? _cancellation;

    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public FileOperationKind Kind { get; init; }
    public required string Title { get; init; }
    public string SourceSummary { get; init; } = string.Empty;
    public string DestinationPath { get; init; } = string.Empty;

    public FileOperationStatus Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(IsActive));
                OnPropertyChanged(nameof(CanCancel));
            }
        }
    }

    public bool IsActive => Status is FileOperationStatus.Pending or FileOperationStatus.Running;
    public bool CanCancel => IsActive && _cancellation != null && !_cancellation.IsCancellationRequested;

    public string CurrentItemName
    {
        get => _currentItemName;
        set => SetProperty(ref _currentItemName, value);
    }

    public int ProcessedItems
    {
        get => _processedItems;
        set => SetProperty(ref _processedItems, value);
    }

    public int TotalItems
    {
        get => _totalItems;
        set => SetProperty(ref _totalItems, value);
    }

    public long ProcessedBytes
    {
        get => _processedBytes;
        set => SetProperty(ref _processedBytes, value);
    }

    public long TotalBytes
    {
        get => _totalBytes;
        set => SetProperty(ref _totalBytes, value);
    }

    public double PercentComplete
    {
        get => _percentComplete;
        set => SetProperty(ref _percentComplete, Math.Clamp(value, 0, 100));
    }

    public TimeSpan Elapsed
    {
        get => _elapsed;
        set => SetProperty(ref _elapsed, value);
    }

    public string Summary
    {
        get => _summary;
        set => SetProperty(ref _summary, value);
    }

    public List<OperationItemError> Errors { get; } = new();

    public void AttachCancellation(CancellationTokenSource cts)
    {
        _cancellation = cts;
        OnPropertyChanged(nameof(CanCancel));
    }

    public void RequestCancel()
    {
        try
        {
            _cancellation?.Cancel();
        }
        catch (ObjectDisposedException) { }
        OnPropertyChanged(nameof(CanCancel));
    }
}

public sealed class FileOperationResult
{
    public FileOperationKind Kind { get; init; }
    public FileOperationStatus Status { get; init; }
    public int SucceededCount { get; init; }
    public int SkippedCount { get; init; }
    public long BytesTransferred { get; init; }
    public bool WasCancelled { get; init; }
    public List<OperationItemError> Errors { get; init; } = new();
    public List<string> CreatedOrTargetPaths { get; init; } = new();
    public List<(string Source, string Destination)> MovedPairs { get; init; } = new();
    public string SummaryMessage { get; init; } = string.Empty;
    public TimeSpan Elapsed { get; init; }
}
