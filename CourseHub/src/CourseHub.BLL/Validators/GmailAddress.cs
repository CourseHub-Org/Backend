using System.Text.RegularExpressions;

namespace CourseHub.BLL.Validators;

public static class GmailAddress
{
    private static readonly Regex Pattern = new(
        @"\A(?<local>[A-Za-z0-9]+(?:\.[A-Za-z0-9]+)*)(?:\+[A-Za-z0-9]+(?:[._-][A-Za-z0-9]+)*)?@gmail\.com\z",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool IsValid(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        var normalized = email.Trim();
        if (normalized.Length > 254) return false;
        var at = normalized.IndexOf('@');
        return at is > 0 and <= 64 && Pattern.IsMatch(normalized);
    }
}
