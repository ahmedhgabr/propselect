using System.Text.RegularExpressions;
using PropSelect.Domain.Common;

namespace PropSelect.Application.Common;

/// <summary>Collects every problem in a request, so the page can show them together.</summary>
internal sealed partial class Check
{
    private readonly Dictionary<string, string[]> _errors = [];

    public Check Text(string field, string? value, int maxLength = LocalizedText.MaxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return Fail(field, "required");
        return value.Trim().Length > maxLength ? Fail(field, "tooLong") : this;
    }

    public Check Code(string field, string? value)
    {
        Text(field, value, 40);
        return !_errors.ContainsKey(field) && !CodePattern().IsMatch(value!.Trim()) ? Fail(field, "code") : this;
    }

    public Check That(string field, bool valid, string code = "invalid") => valid ? this : Fail(field, code);

    public void Throw()
    {
        if (_errors.Count > 0) throw new InvalidInputException(_errors);
    }

    private Check Fail(string field, string code)
    {
        _errors.TryAdd(field, [code]);
        return this;
    }

    public static bool IsCode(string value) => CodePattern().IsMatch(value);

    [GeneratedRegex("^[A-Za-z0-9]+(-[A-Za-z0-9]+)*$")]
    private static partial Regex CodePattern();
}
