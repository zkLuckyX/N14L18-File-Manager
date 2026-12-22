using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.Services;

public sealed class FileSystemService : IFileSystemService
{
    private readonly ILoggingService? _log;

    public FileSystemService(ILoggingService? log = null)
    {
        _log = log;
    }

    public Task<IReadOnlyList<FileItem>> ListDirectoryAsync(
        string path,
        bool includeHidden,
        bool includeSystem,
        bool showExtensions,
        CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<FileItem>>(() =>
        {
            var items = new List<FileItem>();
            var dirInfo = new DirectoryInfo(path);
            if (!dirInfo.Exists)
                throw new DirectoryNotFoundException($"Folder not found: {path}");

            var enumOptions = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = false,
                ReturnSpecialDirectories = false,
                AttributesToSkip = 0
            };

            foreach (FileSystemInfo entry in dirInfo.EnumerateFileSystemInfos("*", enumOptions))
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    FileAttributes attrs = entry.Attributes;
                    bool isHidden = (attrs & FileAttributes.Hidden) != 0 || (!OperatingSystem.IsWindows() && entry.Name.StartsWith('.'));
                    bool isSystem = (attrs & FileAttributes.System) != 0;

                    if (isHidden && !includeHidden) continue;
                    if (isSystem && !includeSystem) continue;

                    bool isDir = entry is DirectoryInfo;
                    long size = 0;
                    if (!isDir && entry is FileInfo fi)
                    {
                        try { size = fi.Length; } catch { size = 0; }
                    }

                    string ext = isDir ? string.Empty : entry.Extension;
                    items.Add(new FileItem
                    {
                        Name = entry.Name,
                        FullPath = entry.FullName,
                        Extension = ext,
                        TypeDescription = isDir ? "File folder" : DescribeExtension(ext),
                        Kind = isDir ? EntryKind.Folder : EntryKind.File,
                        IsHidden = isHidden,
                        IsSystem = isSystem,
                        IsReadOnly = (attrs & FileAttributes.ReadOnly) != 0,
                        IsReparsePoint = (attrs & FileAttributes.ReparsePoint) != 0,
                        Size = size,
                        DateModified = SafeDate(() => entry.LastWriteTime),
                        DateCreated = SafeDate(() => entry.CreationTime),
                        DateAccessed = SafeDate(() => entry.LastAccessTime),
                        Attributes = attrs,
                        ShowExtension = showExtensions
                    });
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    _log?.Warning($"Skipped inaccessible entry in '{path}': {entry.Name} ({ex.Message})");
                }
            }

            return items;
        }, cancellationToken);
    }

    public IReadOnlyList<DriveEntry> GetDrives()
    {
        var result = new List<DriveEntry>();
        try
        {
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!OperatingSystem.IsWindows())
                    {
                        // Skip synthetic virtual filesystems on Linux test hosts unless real root/tmp
                        if (drive.DriveType == DriveType.Unknown) continue;
                    }

                    bool isReady = drive.IsReady;
                    long total = 0, free = 0;
                    string label = string.Empty, fs = string.Empty;
                    if (isReady)
                    {
                        try { total = drive.TotalSize; } catch { }
                        try { free = drive.AvailableFreeSpace; } catch { }
                        try { label = drive.VolumeLabel; } catch { }
                        try { fs = drive.DriveFormat; } catch { }
                    }

                    result.Add(new DriveEntry
                    {
                        Name = drive.Name,
                        RootPath = drive.RootDirectory.FullName,
                        VolumeLabel = label,
                        FileSystem = fs,
                        Category = MapDriveType(drive.DriveType),
                        IsReady = isReady,
                        TotalBytes = total,
                        FreeBytes = free
                    });
                }
                catch (Exception ex)
                {
                    _log?.Warning($"Failed inspecting drive '{drive.Name}': {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            _log?.Error("Failed enumerating drives.", ex);
        }
        return result;
    }

    public ItemPropertiesInfo GetItemProperties(string path, IPlatformService? platform = null)
    {
        // Check drive root first
        var drive = GetDrives().FirstOrDefault(d =>
            string.Equals(d.RootPath.TrimEnd('\\', '/'), path.TrimEnd('\\', '/'),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));

        if (drive != null)
        {
            return new ItemPropertiesInfo
            {
                Name = drive.DisplayTitle,
                FullPath = drive.RootPath,
                TypeDescription = $"{drive.Category} Drive",
                IsDirectory = true,
                ExactBytes = drive.TotalBytes,
                Drive = drive
            };
        }

        if (Directory.Exists(path))
        {
            var di = new DirectoryInfo(path);
            var attrs = di.Attributes;
            return new ItemPropertiesInfo
            {
                Name = string.IsNullOrEmpty(di.Name) ? di.FullName : di.Name,
                FullPath = di.FullName,
                TypeDescription = platform?.GetFileTypeDescription(di.FullName, true) ?? "File folder",
                IsDirectory = true,
                Created = SafeDate(() => di.CreationTime),
                Modified = SafeDate(() => di.LastWriteTime),
                Accessed = SafeDate(() => di.LastAccessTime),
                IsReadOnly = (attrs & FileAttributes.ReadOnly) != 0,
                IsHidden = (attrs & FileAttributes.Hidden) != 0,
                IsSystem = (attrs & FileAttributes.System) != 0,
                IsReparsePoint = (attrs & FileAttributes.ReparsePoint) != 0
            };
        }

        var fi = new FileInfo(path);
        if (!fi.Exists)
            throw new FileNotFoundException($"Item not found: {path}", path);

        var fileAttrs = fi.Attributes;
        return new ItemPropertiesInfo
        {
            Name = fi.Name,
            FullPath = fi.FullName,
            Extension = fi.Extension,
            TypeDescription = platform?.GetFileTypeDescription(fi.FullName, false) ?? DescribeExtension(fi.Extension),
            IsDirectory = false,
            ExactBytes = fi.Length,
            Created = SafeDate(() => fi.CreationTime),
            Modified = SafeDate(() => fi.LastWriteTime),
            Accessed = SafeDate(() => fi.LastAccessTime),
            IsReadOnly = (fileAttrs & FileAttributes.ReadOnly) != 0,
            IsHidden = (fileAttrs & FileAttributes.Hidden) != 0,
            IsSystem = (fileAttrs & FileAttributes.System) != 0,
            IsReparsePoint = (fileAttrs & FileAttributes.ReparsePoint) != 0,
            OpensWith = platform?.GetAssociatedAppName(fi.FullName) ?? string.Empty
        };
    }

    public void SetAttributes(string path, bool isReadOnly, bool isHidden)
    {
        FileAttributes attrs = File.GetAttributes(path);
        attrs = isReadOnly ? attrs | FileAttributes.ReadOnly : attrs & ~FileAttributes.ReadOnly;
        attrs = isHidden ? attrs | FileAttributes.Hidden : attrs & ~FileAttributes.Hidden;
        File.SetAttributes(path, attrs);
    }

    public string? ResolveParentPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            string trimmed = path.TrimEnd('\\', '/');
            if (trimmed.Length == 2 && char.IsLetter(trimmed[0]) && trimmed[1] == ':')
                return null; // Drive root

            // UNC share root \\server\share
            if (trimmed.StartsWith(@"\\", StringComparison.Ordinal))
            {
                var parts = trimmed.TrimStart('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length <= 2) return null;
                return @"\\" + string.Join(@"\", parts.Take(parts.Length - 1));
            }

            return Directory.GetParent(trimmed)?.FullName;
        }
        catch
        {
            return null;
        }
    }

    public bool Exists(string path) => File.Exists(path) || Directory.Exists(path);
    public bool IsDirectory(string path) => Directory.Exists(path);

    public static string DescribeExtension(string extension)
    {
        if (string.IsNullOrWhiteSpace(extension)) return "File";
        return extension.ToLowerInvariant() switch
        {
            ".txt" => "Text Document",
            ".md" => "Markdown Document",
            ".pdf" => "PDF Document",
            ".doc" or ".docx" => "Word Document",
            ".xls" or ".xlsx" => "Spreadsheet",
            ".csv" => "CSV Document",
            ".ppt" or ".pptx" => "Presentation",
            ".png" => "PNG Image",
            ".jpg" or ".jpeg" => "JPEG Image",
            ".gif" => "GIF Image",
            ".bmp" => "Bitmap Image",
            ".webp" => "WebP Image",
            ".svg" => "SVG Vector Image",
            ".ico" => "Icon File",
            ".zip" => "ZIP Archive",
            ".7z" => "7-Zip Archive",
            ".rar" => "RAR Archive",
            ".tar" or ".gz" => "Compressed Archive",
            ".exe" => "Application",
            ".dll" => "Application Extension",
            ".msi" => "Windows Installer",
            ".bat" or ".cmd" => "Command Script",
            ".ps1" => "PowerShell Script",
            ".json" => "JSON File",
            ".xml" => "XML Document",
            ".html" or ".htm" => "HTML Document",
            ".css" => "Stylesheet",
            ".js" => "JavaScript File",
            ".ts" => "TypeScript File",
            ".cs" => "C# Source File",
            ".py" => "Python Script",
            ".log" => "Log File",
            ".mp3" or ".wav" or ".flac" or ".m4a" or ".ogg" => "Audio File",
            ".mp4" or ".mkv" or ".avi" or ".mov" or ".webm" => "Video File",
            _ => $"{extension.TrimStart('.').ToUpperInvariant()} File"
        };
    }

    private static DriveCategory MapDriveType(DriveType type) => type switch
    {
        DriveType.Fixed => DriveCategory.Fixed,
        DriveType.Removable => DriveCategory.Removable,
        DriveType.Network => DriveCategory.Network,
        DriveType.CDRom => DriveCategory.Optical,
        DriveType.Ram => DriveCategory.Ram,
        _ => DriveCategory.Unknown
    };

    private static DateTime? SafeDate(Func<DateTime> getter)
    {
        try
        {
            var dt = getter();
            return dt.Year > 1601 ? dt : null;
        }
        catch
        {
            return null;
        }
    }
}
