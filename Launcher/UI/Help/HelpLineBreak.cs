namespace SteambirdsLauncher.UI;

// Where a help paragraph may break a line besides its spaces. Chinese and Japanese are written without spaces, so a line
// breaks between any two of their characters, except before closing punctuation and after an opening bracket or quote.
// Text in the Latin alphabet is not affected: it breaks at its spaces.
internal static class HelpLineBreak
{
    private const string NeverStarts = "，。、；：！？）」』】》〉”’％…·,.;:!?)]}%";
    private const string NeverEnds = "（「『【《〈“‘([{";

    private static bool IsWide(char c) =>
        c is >= '\u3000' and <= '\u30FF' or >= '\u3400' and <= '\u4DBF' or >= '\u4E00' and <= '\u9FFF'
            or >= '\uF900' and <= '\uFAFF' or >= '\uFF00' and <= '\uFFEF';

    // May a line end between these two characters, with no space between them?
    public static bool Between(char before, char after) =>
        before != '\0' && before != ' ' && (IsWide(before) || IsWide(after))
        && NeverStarts.IndexOf(after) < 0 && NeverEnds.IndexOf(before) < 0;

    // Closing punctuation stays on the line of what it closes.
    public static bool Closes(char c) => NeverStarts.IndexOf(c) >= 0;

    public static bool Opens(char c) => NeverEnds.IndexOf(c) >= 0;

    // Where the piece that starts at "from" ends: the next space, or the next place a line may break.
    public static int PieceEnd(string text, int from)
    {
        int at = from + 1;
        while (at < text.Length && text[at] != ' ' && !Between(text[at - 1], text[at])) at++;
        return at;
    }
}
