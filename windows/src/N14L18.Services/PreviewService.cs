using System.Text;
using N14L18.Core;
using N14L18.Core.Formatting;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.Services;

/// <summary>
/// Safe offline preview loader for plain text and image files plus metadata-only media summaries.
/// Never executes scripts, installers, macros, or active content.
/// </summary>
public sealed class PreviewService : IPreviewService
{
    private const long MaxImagePreviewBytes = 25 * 1024 * 1024;

    public Task<PreviewContent> LoadPreviewAsync(string path, CancellationToken cancellationToken = default)
    {
        return Task.Run(async () =>
        {
            if (string.IsNullOrWhiteSpace(path) || AppConstants.IsVirtualPath(path))
                return new PreviewContent { Kind = PreviewKind.None };

            if (Directory.Exists(path))
            {
                return new PreviewContent
                {
                    Kind = PreviewKind.Unsupported,
                    FilePath = path,
                    Title = Path.GetFileName(path),
                    NoticeMessage = "Folder selected. Use Properties or Folder Size Analyser for recursive size details."
                };
            }

            if (!File.Exists(path))
                return new PreviewContent { Kind = PreviewKind.None };

            var fi = new FileInfo(path);
            string ext = fi.Extension;
            string meta = $"{FileSystemService.DescribeExtension(ext)} • {ByteSizeFormatter.FormatExact(fi.Length)} • Modified {fi.LastWriteTime:yyyy-MM-dd HH:mm}";

            if (AppConstants.SupportedImageExtensions.Contains(ext))
            {
                if (fi.Length > MaxImagePreviewBytes)
                {
                    return new PreviewContent
                    {
                        Kind = PreviewKind.Unsupported,
                        FilePath = path,
                        Title = fi.Name,
                        MetadataSummary = meta,
                        NoticeMessage = "Image exceeds the 25 MB inline preview limit. Use Open with default app."
                    };
                }

                byte[] bytes = await File.ReadAllBytesAsync(path, cancellationToken);
                return new PreviewContent
                {
                    Kind = PreviewKind.Image,
                    FilePath = path,
                    Title = fi.Name,
                    MetadataSummary = meta,
                    ImageBytes = bytes
                };
            }

            if (AppConstants.MediaMetadataExtensions.Contains(ext))
            {
                return new PreviewContent
                {
                    Kind = PreviewKind.MediaMetadata,
                    FilePath = path,
                    Title = fi.Name,
                    MetadataSummary = meta,
                    NoticeMessage = "Audio/video playback is intentionally not embedded to keep N14L18 lightweight and offline-safe. Click Open to launch in your default app."
                };
            }

            if (string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase))
            {
                return new PreviewContent
                {
                    Kind = PreviewKind.Unsupported,
                    FilePath = path,
                    Title = fi.Name,
                    MetadataSummary = meta,
                    NoticeMessage = "PDF rendering is not bundled in this lightweight build. Click Open to view in your default PDF reader."
                };
            }

            // Active/executable/script files are shown as metadata or safe inert text only if explicitly plain-text extension
            if (AppConstants.DefaultTextExtensions.Contains(ext))
            {
                long readLimit = Math.Min(fi.Length, AppConstants.MaxTextPreviewBytes);
                bool truncated = fi.Length > AppConstants.MaxTextPreviewBytes;
                byte[] buffer = new byte[readLimit];
                await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                int totalRead = 0;
                while (totalRead < buffer.Length)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int n = await fs.ReadAsync(buffer.AsMemory(totalRead, buffer.Length - totalRead), cancellationToken);
                    if (n == 0) break;
                    totalRead += n;
                }

                // Detect binary payload inside a text extension
                if (buffer.AsSpan(0, Math.Min(totalRead, 2048)).Contains((byte)0))
                {
                    return new PreviewContent
                    {
                        Kind = PreviewKind.Unsupported,
                        FilePath = path,
                        Title = fi.Name,
                        MetadataSummary = meta,
                        NoticeMessage = "This file appears to contain binary data and cannot be previewed safely as text."
                    };
                }

                string text = Encoding.UTF8.GetString(buffer, 0, totalRead);
                return new PreviewContent
                {
                    Kind = PreviewKind.Text,
                    FilePath = path,
                    Title = fi.Name,
                    MetadataSummary = meta,
                    TextContent = text,
                    IsTruncated = truncated,
                    NoticeMessage = truncated ? $"Showing first {ByteSizeFormatter.Format(AppConstants.MaxTextPreviewBytes)} of {ByteSizeFormatter.Format(fi.Length)}." : string.Empty
                };
            }

            return new PreviewContent
            {
                Kind = PreviewKind.Unsupported,
                FilePath = path,
                Title = fi.Name,
                MetadataSummary = meta,
                NoticeMessage = "No safe built-in preview is available for this file type. Click Open to launch it with its default application."
            };
        }, cancellationToken);
    }
}
