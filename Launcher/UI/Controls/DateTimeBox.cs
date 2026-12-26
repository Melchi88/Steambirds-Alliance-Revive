using System.Globalization;

namespace SteambirdsLauncher.UI;

// A date and a time to the minute, in the format the host's files use ("2026-12-24 18:00"), in the colors of the theme (the system's
// date picker stays white in the dark theme). Type it, or put the caret on a part and press Up or Down (or turn the wheel) to step that
// part: the year, the month, the day, the hour or the minute. The weekday is written beside it, so "the 24th" is also "a Thursday".
// Something that is not a date turns the text red and the box keeps the last good value when it loses the focus.
internal sealed class DateTimeBox : Panel
{
    public const string Format = "yyyy-MM-dd HH:mm";

    private readonly ThemedTextBox box;
    private readonly Label weekday;
    private DateTime value;
    private bool rendering;

    public event EventHandler? ValueChanged;

    public DateTimeBox()
    {
        box = new ThemedTextBox { Width = 150, MaxLength = 16, Location = new Point(0, 0) };
        weekday = Ui.Note("");
        weekday.AutoSize = false;
        weekday.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(box);
        Controls.Add(weekday);
        Margin = new Padding(3, 3, 3, 3);

        box.TextChanged += (_, _) => OnTyped();
        box.KeyDown += (_, e) =>
        {
            int step = e.KeyCode == Keys.Up ? 1 : e.KeyCode == Keys.Down ? -1 : 0;
            if (step == 0) return;
            StepAtCaret(step);
            e.Handled = true;
            e.SuppressKeyPress = true;
        };
        box.MouseWheel += (_, e) =>
        {
            if (!box.Focused) return;
            StepAtCaret(e.Delta > 0 ? 1 : -1);
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
        };
        box.Leave += (_, _) => Render();
        value = Truncate(DateTime.Now);
        Render();
        PlaceParts();
    }

    // The value, to the minute. Setting it does not raise ValueChanged.
    public DateTime Value
    {
        get => value;
        set
        {
            this.value = Truncate(value);
            Render();
        }
    }

    // False while the text is not a date (the value is the last good one).
    public bool IsValid { get; private set; } = true;

    private static DateTime Truncate(DateTime time) => new DateTime(time.Year, time.Month, time.Day, time.Hour, time.Minute, 0);

    public override Size GetPreferredSize(Size proposedSize) => new Size(Dpi.Px(this, 150 + 110), box.Height);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        PlaceParts();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        PlaceParts();
    }

    private void PlaceParts()
    {
        box.Width = Dpi.Px(this, 150);
        weekday.SetBounds(box.Right + Dpi.Px(this, 8), 0, Dpi.Px(this, 100), box.Height);
        Size = new Size(weekday.Right, box.Height);
    }

    private void Render()
    {
        rendering = true;
        int caret = box.SelectionStart;
        box.Text = value.ToString(Format, CultureInfo.InvariantCulture);
        box.SelectionStart = Math.Min(caret, box.Text.Length);
        weekday.Text = value.ToString("dddd", CultureInfo.CurrentCulture);
        IsValid = true;
        box.ForeColor = Theme.P.Text;
        rendering = false;
    }

    private void OnTyped()
    {
        if (rendering) return;
        if (DateTime.TryParseExact(box.Text.Trim(), Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
        {
            IsValid = true;
            box.ForeColor = Theme.P.Text;
            if (parsed != value)
            {
                value = parsed;
                weekday.Text = value.ToString("dddd", CultureInfo.CurrentCulture);
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        else
        {
            IsValid = false;
            box.ForeColor = Theme.P.Bad;
        }
    }

    // Up and Down: the part under the caret goes one step.
    private void StepAtCaret(int step)
    {
        int caret = box.SelectionStart;
        DateTime next = caret switch
        {
            <= 4 => value.AddYears(step),
            <= 7 => value.AddMonths(step),
            <= 10 => value.AddDays(step),
            <= 13 => value.AddHours(step),
            _ => value.AddMinutes(step)
        };
        value = Truncate(next);
        Render();
        box.SelectionStart = Math.Min(caret, box.Text.Length);
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }
}
