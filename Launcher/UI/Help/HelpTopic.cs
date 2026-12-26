using System.Text;

namespace SteambirdsLauncher.UI;

internal enum HelpBadgeKind { Neutral, Good, Warn, Info }

// A short fact of a setting shown as a chip: the words (already translated), how it reads and an icon of Icons.
internal readonly record struct HelpBadge(string Text, HelpBadgeKind Kind, string Icon = "");

// One page of a help window: a title and its paragraphs (English texts; the window translates each one with L.T, so every
// paragraph is a line of the language file). The marks at the start of a paragraph say what it is (UI\Help\HelpMarkup.cs):
//
//   "## "          a sub-heading
//   "- "           an item of a list
//   "+ "           a numbered step (the numbers restart at each sub-heading)
//   "@ "           the legend of the picture above it, numbered like the marks on the picture
//   "% Name "      an item of a list marked with an icon (a name of Icons: Info, Warning, Check, Restart, Play...)
//   "> "           a tip, in a box
//   "~ "           a caption under a picture
//   "=> "          buttons: one for each [text](target) of the paragraph
//   "{figure:id}"  an animated diagram (UI\Help\Figures)
//   "{shot:a,b}"   a picture of the editor as it is now, with the parts a and b numbered (not translated)
//
// Inside a text: **bold**, `key` and [text](target). Targets: "#id" (a topic of this help), "ai#id" (a topic of the help of
// another editor), "show:map/palette" (opens the editor and marks the part) and "do:map/example" (the editor does it).
// The "?" notes use the same marks (UI\Help\HelpPopup.cs): their texts are already translated (Translated).
internal sealed class HelpTopic
{
    private string? id;

    public HelpTopic(string title, params string[] paragraphs)
    {
        Title = title;
        Paragraphs = paragraphs;
    }

    public string Title { get; }
    public IReadOnlyList<string> Paragraphs { get; }

    // What links name the topic by. By default the English title in lower case with dashes.
    public string Id
    {
        get => id ??= Slug(Title);
        init => id = value;
    }

    // A step-by-step guide: listed first and marked in the list of topics.
    public bool Tutorial { get; init; }

    // The texts are already in the launcher's language (a "?" of a setting): they are not looked up again.
    public bool Translated { get; init; }

    // Short facts shown as chips under the title (the default value, what needs a restart).
    public IReadOnlyList<HelpBadge> Badges { get; init; } = Array.Empty<HelpBadge>();

    private static string Slug(string title)
    {
        var sb = new StringBuilder(title.Length);
        foreach (char c in title.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        return sb.ToString().Trim('-');
    }
}
