using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Data.Converters;

namespace CorestrapMac;

/// <summary>
/// Upstream strings contain Markdown links ("[Learn more]({0})") and {0} placeholders rendered by a WPF
/// Markdown control. This turns them into plain text: links keep their label, placeholders take the
/// converter parameter.
/// </summary>
public sealed partial class PlainTextConverter : IValueConverter
{
    [GeneratedRegex(@"\[([^\]]+)\]\(([^)]*)\)")]
    private static partial Regex MarkdownLink();

    public static string ToPlain(string? text, string? argument = null)
    {
        if (string.IsNullOrEmpty(text))
            return "";

        if (argument is not null && text.Contains("{0}"))
            text = text.Replace("{0}", argument);

        text = MarkdownLink().Replace(text, "$1");
        return text.Replace("**", "").Replace("\\n", "\n");
    }

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        ToPlain(value as string, parameter as string);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
