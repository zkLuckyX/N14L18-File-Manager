namespace N14L18.Core.Validation;

/// <summary>
/// Validates file/folder names and protects against path traversal, reserved names,
/// and recursive self-copy/move operations.
/// </summary>
public static class PathValidator
{
    private static readonly HashSet<string> WindowsReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private static readonly char[] ExplicitInvalidFileNameChars =
    [
        '<', '>', ':', '"', '/', '\\', '|', '?', '*', '\0'
    ];

    public static (bool IsValid, string Error) ValidateFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return (false, "Name cannot be empty or contain only whitespace.");

        if (name is "." or "..")
            return (false, "Name cannot be '.' or '..'.");

        if (name.EndsWith(' ') || name.EndsWith('.'))
            return (false, "Name cannot end with a space or a period on Windows.");

        var platformInvalid = Path.GetInvalidFileNameChars();
        foreach (char c in name)
        {
            if (c < 32 || ExplicitInvalidFileNameChars.Contains(c) || platformInvalid.Contains(c))
                return (false, $"Name contains an invalid character: '{(c < 32 ? $"0x{(int)c:X2}" : c.ToString())}'.");
        }

        string baseName = name.Split('.')[0].Trim();
        if (WindowsReservedNames.Contains(baseName))
            return (false, $"'{name}' is a reserved Windows device name.");

        if (name.Length > 255)
            return (false, "Name cannot exceed 255 characters.");

        return (true, string.Empty);
    }

    /// <summary>
    /// Ensures a resolved path stays strictly inside the target root directory (blocks Zip Slip and traversal).
    /// </summary>
    public static bool IsPathInsideRoot(string rootDirectory, string candidatePath)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory) || string.IsNullOrWhiteSpace(candidatePath))
            return false;

        try
        {
            string fullRoot = NormalizeDirectoryPath(Path.GetFullPath(rootDirectory));
            string fullCandidate = Path.GetFullPath(candidatePath);

            StringComparison comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            return fullCandidate.StartsWith(fullRoot, comparison);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Checks whether destinationPath is the same directory as sourcePath or nested beneath it.
    /// </summary>
    public static bool IsSameOrSubdirectory(string sourceDir, string destinationDir)
    {
        if (string.IsNullOrWhiteSpace(sourceDir) || string.IsNullOrWhiteSpace(destinationDir))
            return false;

        try
        {
            string srcFull = NormalizeDirectoryPath(Path.GetFullPath(sourceDir));
            string dstFull = NormalizeDirectoryPath(Path.GetFullPath(destinationDir));
            StringComparison comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            return dstFull.StartsWith(srcFull, comparison);
        }
        catch
        {
            return false;
        }
    }

    public static bool AreSamePath(string pathA, string pathB)
    {
        try
        {
            string a = Path.GetFullPath(pathA).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string b = Path.GetFullPath(pathB).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            StringComparison comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            return string.Equals(a, b, comparison);
        }
        catch
        {
            return false;
        }
    }

    public static string NormalizeDirectoryPath(string fullPath)
    {
        string trimmed = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return trimmed + Path.DirectorySeparatorChar;
    }

    /// <summary>
    /// Builds a safe unique path when choosing "Keep both", e.g., "notes (2).txt".
    /// </summary>
    public static string GetUniqueDestinationPath(string desiredPath)
    {
        if (!File.Exists(desiredPath) && !Directory.Exists(desiredPath))
            return desiredPath;

        string dir = Path.GetDirectoryName(desiredPath) ?? string.Empty;
        bool isDir = Directory.Exists(desiredPath);
        string baseName = isDir ? Path.GetFileName(desiredPath) : Path.GetFileNameWithoutExtension(desiredPath);
        string ext = isDir ? string.Empty : Path.GetExtension(desiredPath);

        for (int i = 2; i < 10000; i++)
        {
            string candidate = Path.Combine(dir, $"{baseName} ({i}){ext}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
                return candidate;
        }

        return Path.Combine(dir, $"{baseName} ({Guid.NewGuid().ToString("N")[..6]}){ext}");
    }

    public static bool IsUncPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        return path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith(@"\\?\", StringComparison.Ordinal);
    }

    public static bool IsReparsePoint(FileSystemInfo info)
    {
        try
        {
            return (info.Attributes & FileAttributes.ReparsePoint) != 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Splits a path into clickable breadcrumb segments (handles Windows drive roots, UNC shares, and POSIX paths).
    /// </summary>
    public static IReadOnlyList<Models.BreadcrumbItem> BuildBreadcrumbs(string path)
    {
        var result = new List<Models.BreadcrumbItem>();
        if (string.IsNullOrWhiteSpace(path)) return result;

        if (string.Equals(path, AppConstants.HomeUri, StringComparison.OrdinalIgnoreCase))
        {
            result.Add(new Models.BreadcrumbItem { Label = "Home", TargetPath = AppConstants.HomeUri, IsLast = true });
            return result;
        }

        if (string.Equals(path, AppConstants.ThisPcUri, StringComparison.OrdinalIgnoreCase))
        {
            result.Add(new Models.BreadcrumbItem { Label = "This PC", TargetPath = AppConstants.ThisPcUri, IsLast = true });
            return result;
        }

        // UNC path: \\server\share\folder\sub
        if (IsUncPath(path))
        {
            string trimmed = path.TrimStart('\\');
            var parts = trimmed.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                string current = $@"\\{parts[0]}\{parts[1]}";
                result.Add(new Models.BreadcrumbItem { Label = $@"\\{parts[0]}\{parts[1]}", TargetPath = current, IsLast = parts.Length == 2 });
                for (int i = 2; i < parts.Length; i++)
                {
                    current = current + @"\" + parts[i];
                    result.Add(new Models.BreadcrumbItem { Label = parts[i], TargetPath = current, IsLast = i == parts.Length - 1 });
                }
            }
            return result;
        }

        // Windows drive path: C:\Folder\Sub
        if (path.Length >= 2 && char.IsLetter(path[0]) && path[1] == ':')
        {
            string root = path[..2] + @"\";
            string rest = path.Length > 2 ? path[2..].TrimStart('\\', '/') : string.Empty;
            var parts = rest.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
            result.Add(new Models.BreadcrumbItem { Label = path[..2], TargetPath = root, IsLast = parts.Length == 0 });
            string current = root;
            for (int i = 0; i < parts.Length; i++)
            {
                current = current.EndsWith('\\') ? current + parts[i] : current + @"\" + parts[i];
                result.Add(new Models.BreadcrumbItem { Label = parts[i], TargetPath = current, IsLast = i == parts.Length - 1 });
            }
            return result;
        }

        // POSIX fallback (used on Linux test environment)
        string full = path.TrimEnd('/');
        if (string.IsNullOrEmpty(full))
        {
            result.Add(new Models.BreadcrumbItem { Label = "/", TargetPath = "/", IsLast = true });
            return result;
        }
        var posixParts = full.TrimStart('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        result.Add(new Models.BreadcrumbItem { Label = "/", TargetPath = "/", IsLast = posixParts.Length == 0 });
        string acc = string.Empty;
        for (int i = 0; i < posixParts.Length; i++)
        {
            acc += "/" + posixParts[i];
            result.Add(new Models.BreadcrumbItem { Label = posixParts[i], TargetPath = acc, IsLast = i == posixParts.Length - 1 });
        }
        return result;
    }

    public static string? SanitizeArchiveEntryRelativePath(string destinationRoot, string entryFullName)
    {
        if (string.IsNullOrEmpty(entryFullName))
            return null;

        // Normalize separators and block absolute paths / drive prefixes / null bytes
        if (entryFullName.Contains('\0'))
            return null;

        string cleaned = entryFullName.Replace('\\', '/');
        if (cleaned.StartsWith('/') || (cleaned.Length >= 2 && char.IsLetter(cleaned[0]) && cleaned[1] == ':'))
            return null;

        var segments = cleaned.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(s => s is ".." or "."))
        {
            // Reject any explicit traversal segment
            if (segments.Contains(".."))
                return null;
        }

        string relative = string.Join(Path.DirectorySeparatorChar, segments);
        if (string.IsNullOrEmpty(relative))
            return null;

        string combined = Path.GetFullPath(Path.Combine(destinationRoot, relative));
        if (!IsPathInsideRoot(destinationRoot, combined))
            return null;

        return combined;
    }
}
