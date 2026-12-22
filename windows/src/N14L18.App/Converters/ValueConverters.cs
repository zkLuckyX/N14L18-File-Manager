using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using N14L18.Core;
using N14L18.Core.Formatting;
using N14L18.Core.Models;

namespace N14L18.App.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool flag = value is bool b && b;
        if (parameter is string s && s == "Invert") flag = !flag;
        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Visibility.Visible;
}

public sealed class NullOrEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool hasContent = value switch
        {
            string s => !string.IsNullOrWhiteSpace(s),
            int i => i > 0,
            _ => value != null
        };
        if (parameter is string p && p == "Invert") hasContent = !hasContent;
        return hasContent ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class ByteArrayToImageConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not byte[] bytes || bytes.Length == 0) return null;
        try
        {
            using var ms = new MemoryStream(bytes);
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.StreamSource = ms;
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class ByteSizeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is long l) return ByteSizeFormatter.Format(l);
        if (value is int i) return ByteSizeFormatter.Format(i);
        return string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class FileItemIconConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not FileItem item) return Application.Current.TryFindResource("IconFile");
        if (item.IsDirectory) return Application.Current.TryFindResource("IconFolder");
        string ext = item.Extension.ToLowerInvariant();
        if (ext is ".zip" or ".7z" or ".rar" or ".tar" or ".gz")
            return Application.Current.TryFindResource("IconArchive");
        if (AppConstants.SupportedImageExtensions.Contains(ext))
            return Application.Current.TryFindResource("IconPictures");
        if (ext is ".cs" or ".xaml" or ".js" or ".ts" or ".py" or ".json" or ".xml" or ".html" or ".css" or ".sql" or ".c" or ".cpp" or ".rs" or ".go")
            return Application.Current.TryFindResource("IconCode");
        if (ext is ".mp3" or ".wav" or ".flac" or ".m4a" or ".ogg")
            return Application.Current.TryFindResource("IconMusic");
        if (ext is ".mp4" or ".mkv" or ".avi" or ".mov" or ".webm")
            return Application.Current.TryFindResource("IconVideos");
        return Application.Current.TryFindResource("IconFile");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class ResourceKeyToGeometryConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string key && Application.Current.TryFindResource(key) is Geometry g)
            return g;
        return Application.Current.TryFindResource("IconFolder");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class OpacityForAvailabilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is bool b && b ? 1.0 : 0.5;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class ViewModeToTileSizeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is ViewMode mode)
        {
            bool isWidth = parameter is string s && s == "Width";
            return mode switch
            {
                ViewMode.LargeIcons => isWidth ? 136.0 : 136.0,
                ViewMode.MediumIcons => isWidth ? 108.0 : 108.0,
                ViewMode.SmallIcons => isWidth ? 220.0 : 40.0,
                _ => isWidth ? 108.0 : 108.0
            };
        }
        return 108.0;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class ViewModeToIconSizeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is ViewMode mode)
        {
            return mode switch
            {
                ViewMode.LargeIcons => 64.0,
                ViewMode.MediumIcons => 42.0,
                ViewMode.SmallIcons => 20.0,
                _ => 18.0
            };
        }
        return 42.0;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
