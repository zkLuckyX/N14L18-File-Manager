using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.Windows;

/// <summary>
/// Windows 10/11 platform service wrapping Shell Recycle Bin, known folders, Explorer/Terminal integration,
/// file type associations, and system theme detection.
/// </summary>
public sealed class WindowsPlatformService : IPlatformService
{
    public event EventHandler? DrivesChanged;
    public event EventHandler? SystemThemeChanged;

    private bool _watchersStarted;

    public string GetKnownFolderPath(KnownFolderKind kind)
    {
        return kind switch
        {
            KnownFolderKind.Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            KnownFolderKind.Documents => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            KnownFolderKind.Pictures => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            KnownFolderKind.Music => Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            KnownFolderKind.Videos => Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            KnownFolderKind.Downloads => GetDownloadsPath(),
            _ => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };
    }

    private static string GetDownloadsPath()
    {
        IntPtr ptr = IntPtr.Zero;
        try
        {
            if (NativeMethods.SHGetKnownFolderPath(NativeMethods.FolderIdDownloads, 0, IntPtr.Zero, out ptr) == 0 && ptr != IntPtr.Zero)
            {
                string? path = Marshal.PtrToStringUni(ptr);
                if (!string.IsNullOrWhiteSpace(path)) return path;
            }
        }
        catch { }
        finally
        {
            if (ptr != IntPtr.Zero) Marshal.FreeCoTaskMem(ptr);
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    public bool IsSystemDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
                return value == 0;
        }
        catch { }
        return false;
    }

    public void OpenWithDefaultApp(string path)
    {
        var psi = new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        };
        Process.Start(psi);
    }

    public void ShowInExplorer(string path)
    {
        string args = File.Exists(path) ? $"/select,\"{path}\"" : $"\"{path}\"";
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = args,
            UseShellExecute = true
        });
    }

    public void OpenTerminal(string directoryPath, bool powerShell)
    {
        if (!Directory.Exists(directoryPath)) return;
        var psi = new ProcessStartInfo
        {
            FileName = powerShell ? "powershell.exe" : "cmd.exe",
            WorkingDirectory = directoryPath,
            UseShellExecute = true
        };
        Process.Start(psi);
    }

    public void OpenRecycleBin()
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = "shell:RecycleBinFolder",
            UseShellExecute = true
        });
    }

    public string GetFileTypeDescription(string path, bool isDirectory)
    {
        try
        {
            var shfi = new NativeMethods.SHFILEINFOW();
            uint attrs = isDirectory ? NativeMethods.FILE_ATTRIBUTE_DIRECTORY : NativeMethods.FILE_ATTRIBUTE_NORMAL;
            IntPtr res = NativeMethods.SHGetFileInfoW(
                path,
                attrs,
                ref shfi,
                (uint)Marshal.SizeOf<NativeMethods.SHFILEINFOW>(),
                NativeMethods.SHGFI_TYPENAME | NativeMethods.SHGFI_USEFILEATTRIBUTES);
            if (res != IntPtr.Zero && !string.IsNullOrWhiteSpace(shfi.szTypeName))
                return shfi.szTypeName;
        }
        catch { }
        return isDirectory ? "File folder" : "File";
    }

    public string GetAssociatedAppName(string path)
    {
        string ext = Path.GetExtension(path);
        if (string.IsNullOrWhiteSpace(ext)) return string.Empty;
        try
        {
            const uint ASSOCSTR_FRIENDLYAPPNAME = 4;
            uint size = 0;
            NativeMethods.AssocQueryStringW(0, ASSOCSTR_FRIENDLYAPPNAME, ext, null, null, ref size);
            if (size == 0 || size > 1024) return string.Empty;
            var sb = new StringBuilder((int)size);
            if (NativeMethods.AssocQueryStringW(0, ASSOCSTR_FRIENDLYAPPNAME, ext, null, sb, ref size) == 0)
                return sb.ToString();
        }
        catch { }
        return string.Empty;
    }

    public (bool Success, string Error) MoveToRecycleBin(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
            return (false, "Item no longer exists.");

        try
        {
            // pFrom must be double-null terminated
            var op = new NativeMethods.SHFILEOPSTRUCTW
            {
                wFunc = NativeMethods.FO_DELETE,
                pFrom = path + "\0\0",
                fFlags = NativeMethods.FOF_ALLOWUNDO | NativeMethods.FOF_NOCONFIRMATION | NativeMethods.FOF_SILENT | NativeMethods.FOF_NOERRORUI
            };
            int result = NativeMethods.SHFileOperationW(ref op);
            if (result == 0 && !op.fAnyOperationsAborted)
                return (true, string.Empty);
            if (op.fAnyOperationsAborted)
                return (false, "Delete was cancelled by Windows.");
            return (false, $"Windows Recycle Bin operation failed (code {result}).");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public (bool Success, string Error) RestoreFromRecycleBin(string originalPath)
    {
        try
        {
            // Locate matching item inside Recycle Bin via Shell.Application COM automation
            Type? shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType == null)
                return (false, "Shell automation is unavailable.");

            dynamic? shell = Activator.CreateInstance(shellType);
            if (shell == null) return (false, "Could not create Shell automation instance.");

            dynamic recycleBin = shell.NameSpace(10); // ssfBITBUCKET
            if (recycleBin == null) return (false, "Could not access Windows Recycle Bin.");

            string targetName = Path.GetFileName(originalPath.TrimEnd('\\', '/'));
            string targetDir = Path.GetDirectoryName(originalPath.TrimEnd('\\', '/')) ?? string.Empty;

            foreach (dynamic item in recycleBin.Items())
            {
                string itemName = (string)recycleBin.GetDetailsOf(item, 0);
                string itemOrigDir = (string)recycleBin.GetDetailsOf(item, 1);

                bool nameMatches = string.Equals(itemName, targetName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Path.GetFileNameWithoutExtension(itemName), Path.GetFileNameWithoutExtension(targetName), StringComparison.OrdinalIgnoreCase);

                if (nameMatches && string.Equals(itemOrigDir.TrimEnd('\\'), targetDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    foreach (dynamic verb in item.Verbs())
                    {
                        string vName = ((string)verb.Name).Replace("&", string.Empty);
                        if (string.Equals(vName, "Restore", StringComparison.OrdinalIgnoreCase))
                        {
                            verb.DoIt();
                            return (true, string.Empty);
                        }
                    }
                    item.InvokeVerb("undelete");
                    return (true, string.Empty);
                }
            }
            return (false, "Item was not found in the Recycle Bin (it may already have been restored or emptied).");
        }
        catch (Exception ex)
        {
            return (false, $"Could not restore from Recycle Bin: {ex.Message}");
        }
    }

    public bool IsPathAccessible(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                using var e = Directory.EnumerateFileSystemEntries(path).GetEnumerator();
                _ = e.MoveNext();
                return true;
            }
            return File.Exists(path);
        }
        catch
        {
            return false;
        }
    }

    public void StartWatchers()
    {
        if (_watchersStarted) return;
        _watchersStarted = true;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public void StopWatchers()
    {
        if (!_watchersStarted) return;
        _watchersStarted = false;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }

    public void NotifyDrivesChanged() => DrivesChanged?.Invoke(this, EventArgs.Empty);

    public static void ApplyDarkTitleBar(IntPtr hwnd, bool isDark) =>
        NativeMethods.ApplyWindowTitleBarTheme(hwnd, isDark);

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
        {
            SystemThemeChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
