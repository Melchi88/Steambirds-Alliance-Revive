using System.Text;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// Where each thing of the page goes.
internal sealed partial class HelpPage
{
    // A stretch of words of one style on one line.
    private sealed class Run
    {
        public Rectangle Bounds;
        public string Text = "";
        public int PlainStart;
        public HelpSpan Span;
        public Font Font = null!;
    }

    // A paragraph on the page.
    private sealed class Item
    {
        public HelpBlock Block = null!;
        public int Top;
        public int Height;
        public readonly List<Run> Runs = new List<Run>();
        public readonly List<ThemedButton> Buttons = new List<ThemedButton>();
        // The diagram or the photo, in page coordinates.
        public Rectangle Picture;
        public HelpFigure? Figure;
        public HelpShotImage? Shot;
        // Said in the place of a picture of the editor that could not be taken.
        public string? Note;
        public readonly List<(Rectangle Bounds, HelpBadge Badge)> Chips = new List<(Rectangle, HelpBadge)>();
        public double Start;
        public double? PausedAt;
    }

    private const TextFormatFlags Measuring = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

    private readonly Dictionary<(string Family, float Size, FontStyle Style), Font> fonts = new Dictionary<(string, float, FontStyle), Font>();

    private Font FontOf(float points, FontStyle style, string? family = null)
    {
        var key = (family ?? Font.FontFamily.Name, points, style);
        if (!fonts.TryGetValue(key, out Font? font))
        {
            font = new Font(key.Item1, points, style, GraphicsUnit.Point);
            fonts[key] = font;
        }
        return font;
    }

    private void DisposeFonts()
    {
        foreach (Font font in fonts.Values) font.Dispose();
        fonts.Clear();
    }

    private void ClearItems()
    {
        foreach (Item item in items)
        {
            foreach (ThemedButton button in item.Buttons)
            {
                Controls.Remove(button);
                button.Dispose();
            }
            item.Shot?.Dispose();
        }
        items.Clear();
    }

    private void Rebuild()
    {
        if (Width <= 0 || building) return;
        building = true;
        int scrolled = -AutoScrollPosition.Y;
        layoutWidth = Width;

        // The pictures are kept: taking them again while the window is resized would be slow and flicker.
        var shots = items.Where(i => i.Shot != null).ToDictionary(i => i.Block, i => i.Shot!);
        var clocks = items.Where(i => i.Figure != null).ToDictionary(i => i.Block, i => (i.Start, i.PausedAt));
        foreach (Item item in items) if (item.Shot != null && blocks.Contains(item.Block)) item.Shot = null;
        ClearItems();

        SuspendLayout();
        AutoScrollPosition = Point.Empty;
        int left = LogicalToDeviceUnits(4);
        int room = Width - left * 2 - SystemInformation.VerticalScrollBarWidth;
        int width = Math.Max(LogicalToDeviceUnits(200), Math.Min(room, LogicalToDeviceUnits(760)));
        int y = LogicalToDeviceUnits(2);
        HelpKind previous = HelpKind.Title;
        float text = Compact ? 9.5f : 10f;

        foreach (HelpBlock block in blocks)
        {
            var item = new Item { Block = block };
            bool list = block.Kind is HelpKind.Bullet or HelpKind.IconBullet or HelpKind.Step or HelpKind.Legend;
            bool afterList = previous is HelpKind.Bullet or HelpKind.IconBullet or HelpKind.Step or HelpKind.Legend;
            // Items of one list sit close; the paragraph after a list gets the room of a paragraph.
            if (afterList && !list) y += LogicalToDeviceUnits(6);
            if (block.Kind == HelpKind.Heading && previous != HelpKind.Title) y += LogicalToDeviceUnits(8);
            item.Top = y;

            switch (block.Kind)
            {
                case HelpKind.Title:
                    float title = Compact ? 11.5f : 16f;
                    y = Flow(item, left, y, width, title, FontStyle.Bold, Theme.Heading(title).FontFamily.Name) + LogicalToDeviceUnits(Compact ? 5 : 10);
                    break;
                case HelpKind.Badges:
                    y = Chips(item, left, y, width) + LogicalToDeviceUnits(Compact ? 8 : 10);
                    break;
                case HelpKind.Heading:
                    float heading = Compact ? 10f : 12f;
                    y = Flow(item, left, y, width, heading, FontStyle.Bold, Theme.Heading(heading).FontFamily.Name) + LogicalToDeviceUnits(6);
                    break;
                case HelpKind.Text:
                    y = Flow(item, left, y, width, text, FontStyle.Regular) + LogicalToDeviceUnits(Compact ? 7 : 9);
                    break;
                case HelpKind.Caption:
                    y = Flow(item, left, y, width, text - 1f, FontStyle.Italic) + LogicalToDeviceUnits(Compact ? 7 : 10);
                    break;
                case HelpKind.Bullet:
                case HelpKind.IconBullet:
                    int indent = LogicalToDeviceUnits(Compact ? 22 : 24);
                    y = Flow(item, left + indent, y, width - indent, text, FontStyle.Regular) + LogicalToDeviceUnits(4);
                    break;
                case HelpKind.Step:
                case HelpKind.Legend:
                    int numbered = LogicalToDeviceUnits(Compact ? 28 : 32);
                    y = Flow(item, left + numbered, y + LogicalToDeviceUnits(2), width - numbered, text, FontStyle.Regular)
                        + LogicalToDeviceUnits(Compact ? 5 : 7);
                    break;
                case HelpKind.Tip:
                    y = Flow(item, left + LogicalToDeviceUnits(14), y + LogicalToDeviceUnits(8), width - LogicalToDeviceUnits(24), text, FontStyle.Regular)
                        + LogicalToDeviceUnits(Compact ? 16 : 18);
                    break;
                case HelpKind.Actions:
                    y = Buttons(item, left, y, width) + LogicalToDeviceUnits(10);
                    break;
                case HelpKind.Figure:
                    item.Figure = HelpFigures.Make(block.Argument);
                    if (item.Figure == null) break;
                    int figureWidth = Math.Min(width, LogicalToDeviceUnits(680));
                    item.Picture = new Rectangle(left, y, figureWidth, (int)Math.Round(figureWidth * item.Figure.Ratio));
                    if (clocks.TryGetValue(block, out (double Start, double? PausedAt) kept)) (item.Start, item.PausedAt) = kept;
                    else item.Start = watch.Elapsed.TotalSeconds;
                    y = item.Picture.Bottom + LogicalToDeviceUnits(8);
                    break;
                case HelpKind.Shot:
                    item.Shot = shots.TryGetValue(block, out HelpShotImage? taken) ? taken : Shoot?.Invoke(block.Argument);
                    if (item.Shot == null)
                    {
                        item.Note = L.T("Open this screen in the launcher to see its picture here, with the parts numbered.");
                        item.Picture = new Rectangle(left, y, width, LogicalToDeviceUnits(30));
                        y = item.Picture.Bottom + LogicalToDeviceUnits(10);
                        break;
                    }
                    float scale = Math.Min(1f, width / (float)item.Shot.Image.Width);
                    item.Picture = new Rectangle(left, y, (int)(item.Shot.Image.Width * scale), (int)(item.Shot.Image.Height * scale));
                    y = item.Picture.Bottom + LogicalToDeviceUnits(10);
                    break;
            }

            item.Height = y - item.Top;
            items.Add(item);
            previous = block.Kind;
        }

        AutoScrollMinSize = new Size(0, y + LogicalToDeviceUnits(12));
        ResumeLayout(true);
        // The page never scrolls sideways. The bar a wider layout left (the window made narrow) is taken away by hand:
        // WinForms keeps it otherwise.
        AutoScroll = false;
        HorizontalScroll.Maximum = 0;
        HorizontalScroll.Visible = false;
        AutoScroll = true;
        AutoScrollPosition = new Point(0, scrolled);
        building = false;
        clock.Enabled = Visible && items.Any(i => i.Figure != null);
        Invalidate();
    }

    // The badges under a title, in as many rows as they need. Returns the bottom of the last row.
    private int Chips(Item item, int left, int top, int width)
    {
        Font font = FontOf(8.5f, FontStyle.Regular);
        int height = TextRenderer.MeasureText("Ag", font, Size.Empty, Measuring).Height + LogicalToDeviceUnits(8);
        int pad = LogicalToDeviceUnits(8);
        int icon = Icons.Available ? LogicalToDeviceUnits(18) : 0;
        int x = left;
        int y = top;
        foreach (HelpBadge badge in item.Block.Badges)
        {
            int chip = TextRenderer.MeasureText(badge.Text, font, Size.Empty, Measuring).Width + pad * 2 + (badge.Icon.Length > 0 ? icon : 0);
            chip = Math.Min(chip, width);
            if (x + chip > left + width && x > left)
            {
                x = left;
                y += height + LogicalToDeviceUnits(5);
            }
            item.Chips.Add((new Rectangle(x, y, chip, height), badge));
            x += chip + LogicalToDeviceUnits(6);
        }
        return y + height;
    }

    // The words of a paragraph, wrapped to the width. Returns the bottom of the last line.
    private int Flow(Item item, int left, int top, int width, float points, FontStyle style, string? family = null)
    {
        Font normal = FontOf(points, style, family);
        int lineHeight = TextRenderer.MeasureText("Ág", normal, Size.Empty, Measuring).Height + LogicalToDeviceUnits(3);
        int space = TextRenderer.MeasureText("a a", normal, Size.Empty, Measuring).Width - TextRenderer.MeasureText("aa", normal, Size.Empty, Measuring).Width;
        int keyPad = LogicalToDeviceUnits(5);

        int plainAt = PlainStartOf(item.Block);
        int x = left;
        int y = top;
        bool pendingSpace = false;
        char previous = '\0'; // the last character placed, to know where Chinese text may break
        Run? open = null;
        var text = new StringBuilder();

        foreach (HelpSpan span in item.Block.Spans)
        {
            Font font = span.Bold ? FontOf(points, style | FontStyle.Bold, family)
                : span.Key ? FontOf(points - 0.5f, style, "Consolas")
                : span.Target != null ? FontOf(points, style | FontStyle.Underline, family)
                : normal;
            open = null;
            int i = 0;
            while (i < span.Text.Length)
            {
                if (span.Text[i] == ' ')
                {
                    pendingSpace = true;
                    i++;
                    plainAt++;
                    continue;
                }
                // A key is one piece, unless a line cannot hold it (a JSON example): then it breaks at the last space that fits.
                // Other text breaks at its spaces, and Chinese also between its characters (HelpLineBreak).
                int end = span.Key ? KeyEnd(span.Text, i, font, width - keyPad * 2) : HelpLineBreak.PieceEnd(span.Text, i);
                if (end < 0) end = span.Text.Length;
                string word = span.Text.Substring(i, end - i);
                int wordWidth = TextRenderer.MeasureText(word, font, Size.Empty, Measuring).Width + (span.Key ? keyPad * 2 : 0);
                int gap = pendingSpace && x > left ? space : 0;
                // Punctuation stuck to the word before never starts a line.
                bool stuck = !pendingSpace && x > left;
                bool glued = stuck && (HelpLineBreak.Closes(word[0]) || word.Length <= 2 && !char.IsLetterOrDigit(word[0])
                    && !HelpLineBreak.Between(previous, word[0]));
                if (x + gap + wordWidth > left + width && x > left && !glued)
                {
                    // An opening bracket stays with the word it opens: it goes to the next line with it.
                    Run? last = !pendingSpace && item.Runs.Count > 0 && item.Runs[^1].Bounds.Y == y && item.Runs[^1].Text.Length > 0
                        && HelpLineBreak.Opens(item.Runs[^1].Text[^1])
                        ? item.Runs[^1] : null;
                    x = left;
                    y += lineHeight;
                    gap = 0;
                    open = null;
                    if (last != null) x = Carry(item, last, x, y, lineHeight, plainAt - 1);
                }
                if (open != null && !span.Key)
                {
                    // Same style, same line: drawn as one stretch, so the spacing is the font's own.
                    open.Text += (gap > 0 ? " " : "") + word;
                    open.Bounds.Width = TextRenderer.MeasureText(open.Text, font, Size.Empty, Measuring).Width;
                    x = open.Bounds.Right;
                }
                else
                {
                    open = new Run
                    {
                        Bounds = new Rectangle(x + gap, y, wordWidth, lineHeight),
                        Text = word,
                        PlainStart = plainAt,
                        Span = span,
                        Font = font
                    };
                    item.Runs.Add(open);
                    x = open.Bounds.Right;
                }
                pendingSpace = false;
                previous = word[^1];
                plainAt += word.Length;
                i = end;
            }
        }
        return y + lineHeight;
    }

    // Takes the bracket at the end of "last" to the start of the next line. Returns where the next word goes.
    private static int Carry(Item item, Run last, int left, int top, int lineHeight, int plainAt)
    {
        string opening = last.Text[^1..];
        var bracket = new Run { Text = opening, PlainStart = plainAt, Span = last.Span, Font = last.Font };
        bracket.Bounds = new Rectangle(left, top, TextRenderer.MeasureText(opening, last.Font, Size.Empty, Measuring).Width, lineHeight);
        last.Text = last.Text[..^1].TrimEnd(' ');
        if (last.Text.Length == 0) item.Runs.Remove(last);
        else last.Bounds.Width = TextRenderer.MeasureText(last.Text, last.Font, Size.Empty, Measuring).Width;
        item.Runs.Add(bracket);
        return bracket.Bounds.Right;
    }

    // Where the piece of a key that starts at "from" ends: its end, or the last space up to which it fits in "width".
    private static int KeyEnd(string text, int from, Font font, int width)
    {
        bool Fits(int to) => TextRenderer.MeasureText(text.Substring(from, to - from), font, Size.Empty, Measuring).Width <= width;
        if (Fits(text.Length)) return text.Length;
        int cut = -1;
        for (int at = text.IndexOf(' ', from + 1); at > 0 && Fits(at); at = text.IndexOf(' ', at + 1)) cut = at;
        return cut > 0 ? cut : text.Length;
    }

    // Where the text of a paragraph starts in the plain text of the page.
    private int PlainStartOf(HelpBlock block)
    {
        int at = 0;
        foreach (HelpBlock other in blocks)
        {
            if (ReferenceEquals(other, block)) return at;
            if (other.Spans.Count == 0) continue;
            foreach (HelpSpan span in other.Spans) at += span.Text.Length;
            at++;
        }
        return at;
    }

    private int Buttons(Item item, int left, int top, int width)
    {
        int x = left;
        int y = top;
        int rowHeight = 0;
        bool first = true;
        foreach (HelpSpan span in item.Block.Spans)
        {
            if (span.Target == null) continue;
            string target = span.Target;
            var button = new ThemedButton { Text = span.Text, Kind = first ? ButtonKind.Primary : ButtonKind.Normal };
            first = false;
            button.Click += (_, _) => LinkClicked?.Invoke(target);
            Size size = button.GetPreferredSize(Size.Empty);
            if (x + size.Width > left + width && x > left)
            {
                x = left;
                y += rowHeight + LogicalToDeviceUnits(6);
                rowHeight = 0;
            }
            button.SetBounds(x, y, size.Width, size.Height);
            Controls.Add(button);
            item.Buttons.Add(button);
            x += size.Width + LogicalToDeviceUnits(8);
            rowHeight = Math.Max(rowHeight, size.Height);
        }
        return y + rowHeight;
    }
}
