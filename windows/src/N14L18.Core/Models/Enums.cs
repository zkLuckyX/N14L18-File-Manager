namespace N14L18.Core.Models;

public enum ViewMode
{
    Details,
    CompactList,
    SmallIcons,
    MediumIcons,
    LargeIcons
}

public enum SortColumn
{
    Name,
    Type,
    Size,
    DateModified
}

public enum SortDirection
{
    Ascending,
    Descending
}

public enum AppThemeMode
{
    System,
    Light,
    Dark
}

public enum StartLocationMode
{
    Home,
    ThisPc,
    CustomFolder
}

public enum FileOperationKind
{
    Copy,
    Move,
    Rename,
    DeleteToRecycleBin,
    PermanentDelete,
    CreateFolder,
    CreateFile,
    ExtractZip,
    CreateZip,
    BatchRename
}

public enum ConflictResolution
{
    Replace,
    Skip,
    KeepBoth,
    Cancel
}

public enum SearchItemFilter
{
    All,
    FilesOnly,
    FoldersOnly
}

public enum PreviewKind
{
    None,
    Text,
    Image,
    MediaMetadata,
    Unsupported
}

public enum EntryKind
{
    Folder,
    File,
    Drive,
    Special
}

public enum KnownFolderKind
{
    Desktop,
    Downloads,
    Documents,
    Pictures,
    Music,
    Videos
}

public enum DriveCategory
{
    Fixed,
    Removable,
    Network,
    Optical,
    Ram,
    Unknown
}

public enum FileOperationStatus
{
    Pending,
    Running,
    Completed,
    CompletedWithErrors,
    Cancelled,
    Failed
}

public enum UndoActionKind
{
    Rename,
    Move,
    CreateFolder,
    CreateFile,
    BatchRename,
    DeleteToRecycleBin
}
