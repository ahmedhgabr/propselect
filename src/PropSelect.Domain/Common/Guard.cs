using System.Text.RegularExpressions;

namespace PropSelect.Domain.Common;

internal static partial class Guard
{
    public static string Text(string? value, string name, int maxLength)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) throw new DomainException($"{name} is required.");
        if (text.Length > maxLength) throw new DomainException($"{name} is longer than {maxLength} characters.");
        return text;
    }

    /// <summary>Codes appear in public URLs, so only letters, digits and hyphens are allowed.</summary>
    public static string Code(string? value, string name)
    {
        var code = Text(value, name, 40);
        if (!CodePattern().IsMatch(code)) throw new DomainException($"{name} may only contain letters, digits and hyphens.");
        return code;
    }

    [GeneratedRegex("^[A-Za-z0-9]+(-[A-Za-z0-9]+)*$")]
    private static partial Regex CodePattern();
}
