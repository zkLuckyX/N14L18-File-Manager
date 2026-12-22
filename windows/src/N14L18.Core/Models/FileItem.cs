using N14L18.Core.Formatting;
using N14L18.Core.Mvvm;

namespace N14L18.Core.Models;

/// <summary>
/// Represents a single filesystem item displayed in a folder listing or search result.
/// </summary>
public sealed class FileItem : ObservableObject
{
    private string _name = string.Empty;
    private string _fullPath = string.Empty;
    private bool _isSelected;
    private bool _isRenaming;
    private string _renameText = string.Empty;
    private byte[]? _thumbnailBytes;

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                OnPropertyChanged(nameof(DisplayName));
            }
        }
    }

    public string FullPath
    {
        get => _fullPath;
        set
        {
            if (SetProperty(ref _fullPath, value))
            {
                OnPropertyChanged(nameof(ParentPath));
            }
        }
    }

    public string ParentPath => Path.GetDirectoryName(FullPath) ?? string.Empty;

    public string Extension { get; init; } = string.Empty;
    public string TypeDescription { get; init; } = string.Empty;
    public EntryKind Kind { get; init; } = EntryKind.File;
    public bool IsDirectory => Kind == EntryKind.Folder || Kind == EntryKind.Drive;
    public bool IsHidden { get; init; }
    public bool IsSystem { get; init; }
    public bool IsReadOnly { get; init; }
    public bool IsReparsePoint { get; init; }
    public long Size { get; init; }
    public DateTime? DateModified { get; init; }
    public DateTime? DateCreated { get; init; }
    public DateTime? DateAccessed { get; init; }
    public FileAttributes Attributes { get; init; }

    /// <summary>
    /// Optional flag controlling whether file extensions are shown in DisplayName.
    /// </summary>
    public bool ShowExtension { get; set; } = true;

    public string DisplayName
    {
        get
        {
            if (IsDirectory || ShowExtension || string.IsNullOrEmpty(Extension))
                return Name;
            if (Name.StartsWith('.') && Name.LastIndexOf('.') == 0)
                return Name; // Preserve dotfiles like .gitignore
            return Path.GetFileNameWithoutExtension(Name);
        }
    }

    public string DisplaySize => IsDirectory ? string.Empty : ByteSizeFormatter.Format(Size);

    public string DisplayDateModified => DateModified?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? string.Empty;

    public string AttributesSummary
    {
        get
        {
            var flags = new List<string>(4);
            if (IsReadOnly) flags.Add("R");
            if (IsHidden) flags.Add("H");
            if (IsSystem) flags.Add("S");
            if (IsReparsePoint) flags.Add("L");
            return string.Join("", flags);
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool IsRenaming
    {
        get => _isRenaming;
        set => SetProperty(ref _isRenaming, value);
    }

    public string RenameText
    {
        get => _renameText;
        set => SetProperty(ref _renameText, value);
    }

    public byte[]? ThumbnailBytes
    {
        get => _thumbnailBytes;
        set => SetProperty(ref _thumbnailBytes, value);
    }

    public bool IsArchiveZip => !IsDirectory && string.Equals(Extension, ".zip", StringComparison.OrdinalIgnoreCase);

    public bool IsImageFile => !IsDirectory && AppConstants.SupportedImageExtensions.Contains(Extension);

    public void RefreshDisplayName(bool showExtensions)
    {
        ShowExtension = showExtensions;
        OnPropertyChanged(nameof(DisplayName));
    }
}
