using System.Drawing.Drawing2D;

namespace SteambirdsLauncher.UI;

// Drawing of the page.
internal sealed partial class HelpPage
{
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Backdrop);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        if (BackColor != Backdrop) BackColor = Backdrop;
        Point offset = AutoScrollPosition;
        Rectangle clip = e.ClipRectangle;
        foreach (Item item in items)
        {
            if (item.Top + item.Height + offset.Y < clip.Top || item.Top + offset.Y > clip.Bottom) continue;
            Decorate(e.Graphics, item, offset, p);
            foreach (Run run in item.Runs) Draw(e.Graphics, item, run, offset, p);
            if (item.Figure != null) DrawFigure(e.Graphics, item, offset, p);
            if (item.Shot != null) DrawShot(e.Graphics, item, offset, p);
            if (item.Note != null) DrawNote(e.Graphics, item, offset, p);
            if (item.Chips.Count > 0) DrawChips(e.Graphics, item, offset, p);
        }
    }

    private void DrawChips(Graphics g, Item item, Point offset, Theme.Palette p)
    {
        Font font = FontOf(8.5f, FontStyle.Regular);
        int pad = LogicalToDeviceUnits(8);
        foreach ((Rectangle bounds, HelpBadge badge) in item.Chips)
        {
            Rectangle chip = bounds;
            chip.Offset(offset);
            Color tone = badge.Kind switch
            {
                HelpBadgeKind.Good => p.Good,
                HelpBadgeKind.Warn => p.Warn,
                HelpBadgeKind.Info => p.AccentText,
                _ => p.Muted
            };
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Dpi.Rounded(chip, chip.Height / 2))
            {
                using var fill = new SolidBrush(Theme.Blend(Backdrop, tone, 0.14f));
                using var edge = new Pen(Theme.Blend(Backdrop, tone, 0.55f));
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }
            g.SmoothingMode = SmoothingMode.Default;
            int x = chip.X + pad;
            if (badge.Icon.Length > 0 && Icons.Available)
            {
                Icons.Draw(g, badge.Icon, new Rectangle(x - LogicalToDeviceUnits(2), chip.Y, LogicalToDeviceUnits(16), chip.Height), tone, 8.5f);
                x += LogicalToDeviceUnits(18);
            }
            TextRenderer.DrawText(g, badge.Text, font, new Rectangle(x, chip.Y, chip.Right - x - pad / 2, chip.Height), p.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    // The mark before a list item, the box of a tip.
    private void Decorate(Graphics g, Item item, Point offset, Theme.Palette p)
    {
        if (item.Runs.Count == 0) return;
        Rectangle first = item.Runs[0].Bounds;
        first.Offset(offset);
        int left = LogicalToDeviceUnits(4) + offset.X;
        switch (item.Block.Kind)
        {
            case HelpKind.IconBullet when Icons.Available && HelpIcons.Glyph(item.Block.Argument) is { Length: > 0 } glyph:
                Icons.Draw(g, glyph, new Rectangle(left, first.Top, LogicalToDeviceUnits(20), first.Height), p.AccentText, Compact ? 9.5f : 10.5f);
                break;
            case HelpKind.IconBullet:
            case HelpKind.Bullet:
                using (var dot = new SolidBrush(p.Accent))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    int size = LogicalToDeviceUnits(6);
                    g.FillEllipse(dot, left + LogicalToDeviceUnits(9), first.Top + (first.Height - size) / 2, size, size);
                    g.SmoothingMode = SmoothingMode.Default;
                }
                break;
            case HelpKind.Step:
            case HelpKind.Legend:
                bool legend = item.Block.Kind == HelpKind.Legend;
                var badge = new Rectangle(left + LogicalToDeviceUnits(2), first.Top + (first.Height - LogicalToDeviceUnits(22)) / 2,
                    LogicalToDeviceUnits(22), LogicalToDeviceUnits(22));
                Badge(g, badge, item.Block.Number, legend ? p.Ember : p.Accent, legend ? Color.White : p.AccentInk);
                break;
            case HelpKind.Tip:
                var box = new Rectangle(left, item.Top + offset.Y + LogicalToDeviceUnits(1),
                    item.Runs.Max(r => r.Bounds.Right) - LogicalToDeviceUnits(4) + LogicalToDeviceUnits(14),
                    item.Height - LogicalToDeviceUnits(10));
                using (var fill = new SolidBrush(Theme.Blend(Backdrop, p.Accent, 0.12f))) g.FillRectangle(fill, box);
                using (var bar = new SolidBrush(p.Accent)) g.FillRectangle(bar, box.Left, box.Top, LogicalToDeviceUnits(4), box.Height);
                break;
            case HelpKind.Heading:
                using (var line = new Pen(p.Border))
                {
                    int y = item.Runs.Max(r => r.Bounds.Bottom) + offset.Y + LogicalToDeviceUnits(1);
                    g.DrawLine(line, left, y, Math.Min(ClientSize.Width - LogicalToDeviceUnits(12), left + LogicalToDeviceUnits(760)), y);
                }
                break;
        }
    }

    private void Badge(Graphics g, Rectangle area, int number, Color fill, Color ink)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(fill)) g.FillEllipse(brush, area);
        g.SmoothingMode = SmoothingMode.Default;
        TextRenderer.DrawText(g, number.ToString(), FontOf(9f, FontStyle.Bold), area, ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private void Draw(Graphics g, Item item, Run run, Point offset, Theme.Palette p)
    {
        // The words of the buttons are on the buttons.
        if (item.Block.Kind == HelpKind.Actions) return;
        Rectangle bounds = run.Bounds;
        bounds.Offset(offset);
        Color color = run.Span.Target != null ? p.AccentText
            : item.Block.Kind is HelpKind.Heading ? p.AccentText
            : item.Block.Kind is HelpKind.Caption ? p.Muted
            : p.Text;
        int keyPad = run.Span.Key ? LogicalToDeviceUnits(5) : 0;
        if (run.Span.Key)
        {
            var cap = new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height - LogicalToDeviceUnits(2));
            using var fill = new SolidBrush(p.SurfaceAlt);
            using var edge = new Pen(p.BorderStrong);
            g.FillRectangle(fill, cap);
            g.DrawRectangle(edge, cap);
            g.DrawLine(edge, cap.Left, cap.Bottom + 1, cap.Right, cap.Bottom + 1);
        }

        foreach ((int start, int length, bool active) in MatchesIn(run))
        {
            int x = bounds.X + keyPad + (start == 0 ? 0 : TextRenderer.MeasureText(g, run.Text.Substring(0, start), run.Font, Size.Empty, Measuring).Width);
            int width = TextRenderer.MeasureText(g, run.Text.Substring(start, length), run.Font, Size.Empty, Measuring).Width;
            using var mark = new SolidBrush(active ? p.Accent : Theme.Blend(Backdrop, p.Accent, 0.42f));
            g.FillRectangle(mark, x, bounds.Y, width, bounds.Height - LogicalToDeviceUnits(3));
            if (active) color = p.AccentInk;
        }
        TextRenderer.DrawText(g, run.Text, run.Font, new Point(bounds.X + keyPad, bounds.Y), color, Measuring);
    }

    // The parts of this stretch that match the search (places inside its text).
    private IEnumerable<(int Start, int Length, bool Active)> MatchesIn(Run run)
    {
        for (int i = 0; i < ranges.Count; i++)
        {
            int from = Math.Max(ranges[i].Start, run.PlainStart);
            int to = Math.Min(ranges[i].Start + ranges[i].Length, run.PlainStart + run.Text.Length);
            if (to > from) yield return (from - run.PlainStart, to - from, i == current);
        }
    }

    private void DrawFigure(Graphics g, Item item, Point offset, Theme.Palette p)
    {
        Rectangle area = item.Picture;
        area.Offset(offset);
        double seconds = (item.PausedAt ?? watch.Elapsed.TotalSeconds) - item.Start;
        GraphicsState state = g.Save();
        try
        {
            g.SetClip(area, CombineMode.Intersect);
            item.Figure!.Draw(g, area, seconds);
        }
        finally
        {
            g.Restore(state);
        }
        using var edge = new Pen(p.Border);
        g.DrawRectangle(edge, area.X, area.Y, area.Width - 1, area.Height - 1);
        if (item.PausedAt == null) return;
        // The pause mark in the corner.
        int bar = LogicalToDeviceUnits(4);
        using var ink = new SolidBrush(p.Muted);
        g.FillRectangle(ink, area.Right - bar * 5, area.Top + bar * 2, bar, bar * 3);
        g.FillRectangle(ink, area.Right - bar * 3, area.Top + bar * 2, bar, bar * 3);
    }

    private void DrawNote(Graphics g, Item item, Point offset, Theme.Palette p)
    {
        Rectangle area = item.Picture;
        area.Offset(offset);
        using var edge = new Pen(p.Border) { DashStyle = DashStyle.Dash };
        g.DrawRectangle(edge, area.X, area.Y, area.Width - 1, area.Height - 1);
        TextRenderer.DrawText(g, item.Note, FontOf(9f, FontStyle.Italic), area, p.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void DrawShot(Graphics g, Item item, Point offset, Theme.Palette p)
    {
        Rectangle area = item.Picture;
        area.Offset(offset);
        HelpShotImage shot = item.Shot!;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(shot.Image, area);
        g.InterpolationMode = InterpolationMode.Default;
        using (var edge = new Pen(p.BorderStrong)) g.DrawRectangle(edge, area.X, area.Y, area.Width - 1, area.Height - 1);

        float scale = area.Width / (float)shot.Image.Width;
        int size = LogicalToDeviceUnits(22);
        var taken = new List<Rectangle>();
        foreach ((Rectangle part, int number) in shot.Marks)
        {
            var box = new Rectangle(area.X + (int)(part.X * scale), area.Y + (int)(part.Y * scale), (int)(part.Width * scale), (int)(part.Height * scale));
            box.Intersect(area);
            if (box.Width <= 0 || box.Height <= 0) continue;
            using (var outline = new Pen(p.Ember, LogicalToDeviceUnits(2))) g.DrawRectangle(outline, box.X + 1, box.Y + 1, box.Width - 3, box.Height - 3);
            // The number sits half outside the corner of the part, so the part's own title is not covered; it stays inside the
            // picture, and moves along it when another number is there.
            var badge = new Rectangle(Math.Clamp(box.X - size / 2, area.X + 2, area.Right - size - 2),
                Math.Clamp(box.Y - size / 2, area.Y + 2, area.Bottom - size - 2), size, size);
            while (taken.Any(badge.IntersectsWith) && badge.Right + size + 2 < area.Right) badge.X += size + 2;
            taken.Add(badge);
            Badge(g, badge, number, p.Ember, Color.White);
        }
    }
}
