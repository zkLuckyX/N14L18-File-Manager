namespace N14L18.Core.Formatting;

public static class ByteSizeFormatter
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];

    public static string Format(long bytes)
    {
        if (bytes < 0) bytes = 0;
        if (bytes < 1024) return $"{bytes} B";

        double value = bytes;
        int unitIndex = 0;
        while (value >= 1024 && unitIndex < Units.Length - 1)
        {
            value /= 1024.0;
            unitIndex++;
        }

        return value >= 100
            ? $"{value:F0} {Units[unitIndex]}"
            : value >= 10
                ? $"{value:F1} {Units[unitIndex]}"
                : $"{value:F2} {Units[unitIndex]}";
    }

    public static string FormatExact(long bytes)
    {
        return $"{Format(bytes)} ({bytes:N0} bytes)";
    }
}
