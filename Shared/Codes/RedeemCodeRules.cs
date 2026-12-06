using System.Globalization;
using System.Text;

namespace SteambirdsShared;

// The two rules of a redeem code that the server and the launcher must agree on: what a code looks like once typed (no spaces, upper
// case) and what counts as a date in "notBefore" and "expires". The server compares codes with Normalize; the launcher's Redeem codes
// page uses the same functions to refuse two codes that the server would read as one, and to say whether a date is understood.
// Compiled into the server (Server\Codes) and the launcher (Launcher\UI\RedeemCodesPage.cs).
public static class RedeemCodeRules
{
    // Longest code kept (what the player types is cut to this).
    public const int MaxLength = 64;

    // The form the server compares: no spaces, upper case.
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var builder = new StringBuilder(text.Length);
        foreach (char c in text)
            if (!char.IsWhiteSpace(c) && !char.IsControl(c)) builder.Append(char.ToUpperInvariant(c));
        return builder.Length > MaxLength ? builder.ToString(0, MaxLength) : builder.ToString();
    }

    // UTC date or date and time ("2026-12-24", "2026-12-24T18:00:00Z"). A date with no zone counts as UTC.
    public static bool TryDate(string? text, out DateTime utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (!DateTimeOffset.TryParse(text.Trim(), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset when))
            return false;
        utc = when.UtcDateTime;
        return true;
    }
}
