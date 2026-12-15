using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Corefinity.Desktop.Converters;

/// <summary>Collapsed for null or empty strings, Visible otherwise. Parameter "invert" reverses it.</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var hasValue = value is not null && (value is not string s || s.Length > 0);
        if (string.Equals(parameter as string, "invert", StringComparison.Ordinal))
        {
            hasValue = !hasValue;
        }

        return hasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Shows UTC timestamps in the user's local time zone. Storage stays UTC.</summary>
public sealed class LocalTimeConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        DateTimeOffset time => time.ToLocalTime().ToString("yyyy-MM-dd HH:mm", culture),
        _ => null,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class FileSizeConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        long bytes when bytes >= 1024 * 1024 => string.Create(culture, $"{bytes / 1024d / 1024d:0.0} MB"),
        long bytes when bytes >= 1024 => string.Create(culture, $"{bytes / 1024d:0.0} KB"),
        long bytes => string.Create(culture, $"{bytes} B"),
        _ => null,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
