using System.Text;

namespace PropSelect.Domain.Inquiries;

public static class PhoneNumber
{
    /// <summary>
    /// Converts input to international form. Accepts Arabic digits. Numbers written
    /// without a country code are read as Egyptian mobiles.
    /// </summary>
    public static bool TryNormalize(string? input, out string normalized)
    {
        normalized = "";
        var trimmed = input?.Trim() ?? "";
        var digits = new StringBuilder();
        for (var i = 0; i < trimmed.Length; i++)
        {
            var c = trimmed[i];
            if (char.IsDigit(c)) digits.Append((int)char.GetNumericValue(c));
            else if (c == '+' && i == 0) digits.Append("00");
            else if (c is not (' ' or '-' or '(' or ')' or '.')) return false;
        }

        var number = digits.ToString();
        if (number.StartsWith("00")) number = number[2..];
        else if (number.Length == 11 && number.StartsWith("01")) number = "20" + number[1..];
        else return false;

        if (number.Length is < 8 or > 15 || number[0] == '0') return false;
        if (number.StartsWith("201") && number.Length != 12) return false;
        normalized = "+" + number;
        return true;
    }
}
