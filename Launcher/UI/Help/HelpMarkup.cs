using System.Text;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

internal enum HelpKind { Title, Badges, Heading, Text, Bullet, IconBullet, Step, Legend, Tip, Caption, Figure, Shot, Actions }

// A piece of a paragraph drawn in one style. Target is set for a link.
internal readonly record struct HelpSpan(string Text, bool Bold, bool Key, string? Target);

// One paragraph of a topic, translated and split into its pieces.
internal sealed class HelpBlock
{
    public HelpKind Kind { get; init; }
    public List<HelpSpan> Spans { get; } = new List<HelpSpan>();
    public List<HelpBadge> Badges { get; } = new List<HelpBadge>();
    // Figure id, the parts of a shot separated by commas, or the icon of an icon item.
    public string Argument { get; set; } = "";
    public int Number { get; set; }
}

// The marks of the help texts (the list of them is in HelpTopic.cs).
internal static class HelpMarkup
{
    public static List<HelpBlock> Parse(HelpTopic topic)
    {
        var blocks = new List<HelpBlock>();
        if (topic.Title.Length > 0)
        {
            var title = new HelpBlock { Kind = HelpKind.Title };
            title.Spans.Add(new HelpSpan(topic.Translated ? topic.Title : L.T(topic.Title), false, false, null));
            blocks.Add(title);
        }
        if (topic.Badges.Count > 0)
        {
            var chips = new HelpBlock { Kind = HelpKind.Badges };
            chips.Badges.AddRange(topic.Badges);
            blocks.Add(chips);
        }

        int step = 0;
        int legend = 0;
        foreach (string source in topic.Paragraphs)
        {
            // Pictures carry no words, so they are not lines of the language file.
            if (source.StartsWith("{figure:", StringComparison.Ordinal))
            {
                blocks.Add(new HelpBlock { Kind = HelpKind.Figure, Argument = Inside(source) });
                continue;
            }
            if (source.StartsWith("{shot:", StringComparison.Ordinal))
            {
                blocks.Add(new HelpBlock { Kind = HelpKind.Shot, Argument = Inside(source) });
                legend = 0;
                continue;
            }

            string line = topic.Translated ? source : L.T(source);
            (HelpKind kind, int skip) = Mark(line);
            var block = new HelpBlock { Kind = kind };
            if (kind == HelpKind.Heading) step = 0;
            if (kind == HelpKind.Step) block.Number = ++step;
            if (kind == HelpKind.Legend) block.Number = ++legend;
            string words = line.Substring(skip);
            if (kind == HelpKind.IconBullet) (block.Argument, words) = IconOf(words);
            Spans(words, block.Spans);
            blocks.Add(block);
        }
        return blocks;
    }

    // "Warning text" of an icon item: the icon's name and the words.
    private static (string Icon, string Words) IconOf(string text)
    {
        int space = text.IndexOf(' ');
        return space < 0 ? ("", text) : (text.Substring(0, space), text.Substring(space + 1));
    }

    private static string Inside(string mark)
    {
        int colon = mark.IndexOf(':');
        return mark.Substring(colon + 1).TrimEnd('}').Trim();
    }

    private static (HelpKind Kind, int Skip) Mark(string line)
    {
        if (line.StartsWith("## ", StringComparison.Ordinal)) return (HelpKind.Heading, 3);
        if (line.StartsWith("=> ", StringComparison.Ordinal)) return (HelpKind.Actions, 3);
        if (line.Length > 1 && line[1] == ' ')
        {
            switch (line[0])
            {
                case '%': return (HelpKind.IconBullet, 2);
                case '-': return (HelpKind.Bullet, 2);
                case '+': return (HelpKind.Step, 2);
                case '@': return (HelpKind.Legend, 2);
                case '>': return (HelpKind.Tip, 2);
                case '~': return (HelpKind.Caption, 2);
            }
        }
        return (HelpKind.Text, 0);
    }

    // **bold**, `key` and [text](target). A mark that is not closed stays as it was written.
    private static void Spans(string text, List<HelpSpan> into)
    {
        var plain = new StringBuilder();
        bool bold = false;
        void Flush()
        {
            if (plain.Length == 0) return;
            into.Add(new HelpSpan(plain.ToString(), bold, false, null));
            plain.Clear();
        }

        int i = 0;
        while (i < text.Length)
        {
            if (text[i] == '*' && i + 1 < text.Length && text[i + 1] == '*' && (bold || text.IndexOf("**", i + 2, StringComparison.Ordinal) > 0))
            {
                Flush();
                bold = !bold;
                i += 2;
                continue;
            }
            if (text[i] == '`')
            {
                int end = text.IndexOf('`', i + 1);
                if (end > i + 1)
                {
                    Flush();
                    into.Add(new HelpSpan(text.Substring(i + 1, end - i - 1), bold, true, null));
                    i = end + 1;
                    continue;
                }
            }
            if (text[i] == '[')
            {
                int close = text.IndexOf("](", i + 1, StringComparison.Ordinal);
                int end = close > 0 ? text.IndexOf(')', close + 2) : -1;
                if (end > 0)
                {
                    string target = text.Substring(close + 2, end - close - 2);
                    if (IsTarget(target))
                    {
                        Flush();
                        into.Add(new HelpSpan(text.Substring(i + 1, close - i - 1), bold, false, target));
                        i = end + 1;
                        continue;
                    }
                }
            }
            plain.Append(text[i]);
            i++;
        }
        Flush();
    }

    // So that a "[...](...)" that is only text (an example of a sentence, a formula) is not taken for a link.
    private static bool IsTarget(string target) =>
        target.Length > 1 && target.IndexOf(' ') < 0 && (target.Contains('#') || target.Contains(':'));

    // A paragraph without its marks: the words alone.
    public static string Strip(string paragraph)
    {
        if (paragraph.StartsWith("{", StringComparison.Ordinal)) return "";
        var spans = new List<HelpSpan>();
        (HelpKind kind, int skip) = Mark(paragraph);
        string words = paragraph.Substring(skip);
        if (kind == HelpKind.IconBullet) words = IconOf(words).Words;
        Spans(words, spans);
        return string.Concat(spans.Select(s => s.Text));
    }

    // The words a reader sees on the page, one paragraph per line (the search counts matches on these).
    public static string Plain(IEnumerable<HelpBlock> blocks)
    {
        var sb = new StringBuilder();
        foreach (HelpBlock block in blocks)
        {
            if (block.Spans.Count == 0) continue;
            foreach (HelpSpan span in block.Spans) sb.Append(span.Text);
            sb.Append('\n');
        }
        return sb.ToString();
    }
}
