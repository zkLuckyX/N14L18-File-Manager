using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using N14L18.Core;
using N14L18.Core.Interfaces;

namespace N14L18.Windows;

/// <summary>
/// Lazy disk-cached image thumbnail generator decoding only the requested pixel width
/// so large image folders stay fast and memory-light.
/// </summary>
public sealed class WindowsThumbnailService : IThumbnailService
{
    private readonly string _cacheDir;

    public WindowsThumbnailService(string? cacheDirectory = null)
    {
        _cacheDir = string.IsNullOrWhiteSpace(cacheDirectory)
            ? AppConstants.GetThumbnailCacheDirectory()
            : cacheDirectory;
    }

    public Task<byte[]?> GetThumbnailAsync(string path, int size, CancellationToken cancellationToken = default)
    {
        return Task.Run<byte[]?>(() =>
        {
            try
            {
                if (!File.Exists(path)) return null;
                var fi = new FileInfo(path);
                if (!AppConstants.SupportedImageExtensions.Contains(fi.Extension)) return null;
                if (fi.Length > 30 * 1024 * 1024 || fi.Length == 0) return null;

                cancellationToken.ThrowIfCancellationRequested();

                Directory.CreateDirectory(_cacheDir);
                string cacheKey = ComputeCacheKey(path, fi.LastWriteTimeUtc.Ticks, fi.Length, size);
                string cachePath = Path.Combine(_cacheDir, cacheKey + ".png");

                if (File.Exists(cachePath))
                    return File.ReadAllBytes(cachePath);

                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = Math.Clamp(size, 32, 256);
                bitmap.StreamSource = fs;
                bitmap.EndInit();
                bitmap.Freeze();

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var ms = new MemoryStream();
                encoder.Save(ms);
                byte[] pngBytes = ms.ToArray();

                try { File.WriteAllBytes(cachePath, pngBytes); } catch { }
                return pngBytes;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }, cancellationToken);
    }

    public void ClearCache()
    {
        try
        {
            if (!Directory.Exists(_cacheDir)) return;
            foreach (string file in Directory.EnumerateFiles(_cacheDir, "*.png"))
            {
                try { File.Delete(file); } catch { }
            }
        }
        catch { }
    }

    public long GetCacheSizeBytes()
    {
        try
        {
            if (!Directory.Exists(_cacheDir)) return 0;
            return new DirectoryInfo(_cacheDir).EnumerateFiles("*.png").Sum(f => f.Length);
        }
        catch
        {
            return 0;
        }
    }

    private static string ComputeCacheKey(string path, long lastWriteTicks, long length, int size)
    {
        string raw = $"{path.ToLowerInvariant()}|{lastWriteTicks}|{length}|{size}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash)[..24];
    }
}
