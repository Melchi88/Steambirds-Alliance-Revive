using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The settings of View > Floor and wall look: sliders for how the map editor draws the floor (a tint from the fog color of the terrain)
// and the walls (contrast, an outline, light on the edge that faces the light, and the shadow they throw). It sits inside the drop-down of
// the menu, so the map behind it changes while a slider moves. Everything goes to the MapLook it was given.
internal sealed class MapLookPanel : Control
{
    private readonly MapLook look;
    private readonly ToolTip tips;
    private readonly List<(Control Control, Action Load)> loaders = new List<(Control, Action)>();
    private readonly List<(string Text, Control Row)> rows = new List<(string, Control)>();
    private readonly List<(string Title, int Y)> sections = new List<(string, int)>();
    private readonly LightPicker light;

    // The widest value any slider writes, so every track has the same length.
    private const string Widest = "+100%";

    public MapLookPanel(MapLook look, ToolTip tips)
    {
        this.look = look;
        this.tips = tips;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.P.Input;
        Font = Control.DefaultFont;

        int labelWidth = Dpi.Px(this, 118);
        int sliderLeft = Dpi.Px(this, 14) + labelWidth;
        int sliderWidth = Dpi.Px(this, 224);
        int rowHeight = Dpi.Px(this, 28);
        int y = Dpi.Px(this, 8);

        void Section(string title)
        {
            sections.Add((L.T(title), y));
            y += Dpi.Px(this, 24);
        }

        void Row(string text, string tip, int min, int max, Func<int> get, Action<int> set, Func<int, string> format, string widest)
        {
            var slider = new ValueSlider { Minimum = min, Maximum = max, Format = format, WidestText = widest, Bounds = new Rectangle(sliderLeft, y, sliderWidth, rowHeight) };
            slider.Value = get();
            slider.ValueChanged += () =>
            {
                set(slider.Value);
                Changed?.Invoke();
            };
            slider.Released += () => Committed?.Invoke();
            tips.SetToolTip(slider, L.T(tip));
            Controls.Add(slider);
            loaders.Add((slider, () => slider.Value = get()));
            rows.Add((L.T(text), slider));
            y += rowHeight;
        }

        Section("Floor");
        Row("Fog tint", "How much of the fog color of the map's terrain the floor takes. A little tint tells the floor apart from the walls; 0 is the game's own picture.",
            0, 100, () => look.FloorTint, v => look.FloorTint = v, v => v == 0 ? L.T("off") : v + "%", Widest);
        Row("Brightness", "Makes the floor lighter or darker. A darker floor makes the walls stand out.",
            -50, 50, () => look.FloorBrightness, v => look.FloorBrightness = v, v => (v > 0 ? "+" : "") + v + "%", Widest);

        y += Dpi.Px(this, 6);
        Section("Walls");
        Row("Contrast", "More contrast, a little more color and a lift in brightness for the wall pictures, so a wall is not the same color as the floor. 0 is the game's own picture.",
            0, 100, () => look.WallContrast, v => look.WallContrast = v, v => v == 0 ? L.T("off") : v + "%", Widest);
        Row("Outline", "A dark line along every wall edge that faces open floor, in pixels. 0 = none.",
            0, 3, () => look.Outline, v => look.Outline = v, v => v == 0 ? L.T("off") : v + " px", Widest);
        Row("Edge light", "A light line on the wall edges that face the light, so a wall looks raised.",
            0, 100, () => look.EdgeLight, v => look.EdgeLight = v, v => v == 0 ? L.T("off") : v + "%", Widest);

        y += Dpi.Px(this, 6);
        Section("Shadow of the walls");
        Row("Strength", "How dark the shadow is where it touches the wall. 0 = no shadow.",
            0, 100, () => look.ShadowStrength, v => look.ShadowStrength = v, v => v == 0 ? L.T("off") : v + "%", Widest);
        Row("Length", "How far the shadow reaches over the floor, in map units (a wall cell is 3 u).",
            1, MapLook.MaxShadowLength, () => look.ShadowLength, v => look.ShadowLength = v, v => (v * 1.5).ToString("0.0") + " u", Widest);

        light = new LightPicker { Bounds = new Rectangle(sliderLeft + Dpi.Px(this, 8), y + Dpi.Px(this, 4), Dpi.Px(this, 66), Dpi.Px(this, 66)) };
        light.Value = look.LightFrom;
        light.ValueChanged += () =>
        {
            look.LightFrom = light.Value;
            Changed?.Invoke();
            Committed?.Invoke();
            Invalidate();
        };
        tips.SetToolTip(light, L.T("Where the light comes from. The shadow falls the other way and the edges that face the light get the edge light."));
        Controls.Add(light);
        loaders.Add((light, () => light.Value = look.LightFrom));
        rows.Add((L.T("Light from"), light));
        y += Dpi.Px(this, 76);

        ThemedButton defaults = Ui.Button(L.T("Default look"), (_, _) => Apply(MapLook.Defaults()));
        ThemedButton plain = Ui.Button(L.T("Game colors only"), (_, _) => Apply(MapLook.Plain()));
        tips.SetToolTip(defaults, L.T("Puts every setting back to how the editor starts: a little fog tint, more wall contrast, shadow and outline."));
        tips.SetToolTip(plain, L.T("Switches every effect off: the floor and the walls are drawn with the game's own pictures, nothing added."));
        defaults.Margin = plain.Margin = new Padding(0);
        defaults.Location = new Point(Dpi.Px(this, 14), y + Dpi.Px(this, 4));
        plain.Location = new Point(defaults.Left + Dpi.Px(this, 140), defaults.Top);
        defaults.Size = new Size(Dpi.Px(this, 130), Dpi.Px(this, 28));
        plain.Size = new Size(Dpi.Px(this, 150), Dpi.Px(this, 28));
        Controls.Add(defaults);
        Controls.Add(plain);
        y += Dpi.Px(this, 44);

        Size = new Size(sliderLeft + sliderWidth + Dpi.Px(this, 14), y);
    }

    // A setting changed (many times during a drag): the map is drawn again.
    public event Action? Changed;

    // The user let go of a slider or picked a direction: a good moment to save the look.
    public event Action? Committed;

    private void Apply(MapLook values)
    {
        look.FloorTint = values.FloorTint;
        look.FloorBrightness = values.FloorBrightness;
        look.WallContrast = values.WallContrast;
        look.ShadowStrength = values.ShadowStrength;
        look.ShadowLength = values.ShadowLength;
        look.LightFrom = values.LightFrom;
        look.Outline = values.Outline;
        look.EdgeLight = values.EdgeLight;
        Reload();
        Changed?.Invoke();
        Committed?.Invoke();
    }

    // The sliders show what the look has (it may have been changed by Reset).
    public void Reload()
    {
        foreach ((Control _, Action load) in loaders) load();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        BackColor = p.Input;
        g.Clear(p.Input);
        using var bold = new Font(Font, FontStyle.Bold);
        foreach ((string title, int y) in sections)
        {
            TextRenderer.DrawText(g, title, bold, new Rectangle(Dpi.Px(this, 14), y, Width - Dpi.Px(this, 28), Dpi.Px(this, 22)), p.AccentText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            using var pen = new Pen(p.Border);
            int line = y + Dpi.Px(this, 21);
            g.DrawLine(pen, Dpi.Px(this, 14), line, Width - Dpi.Px(this, 14), line);
        }
        foreach ((string text, Control row) in rows)
        {
            TextRenderer.DrawText(g, text, Font, new Rectangle(Dpi.Px(this, 14), row.Top, Dpi.Px(this, 114), Math.Min(row.Height, Dpi.Px(this, 28))), p.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
        if (light != null)
        {
            TextRenderer.DrawText(g, MapLook.LightName(look.LightFrom), Font, new Rectangle(light.Right + Dpi.Px(this, 10), light.Top, Width - light.Right - Dpi.Px(this, 20), light.Height),
                p.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    // A three by three grid: the wall in the middle and the eight places the light can come from around it.
    private sealed class LightPicker : Control
    {
        private int value;
        private int hot = -1;

        // The cell of each "light from" index, in reading order without the middle one.
        private static readonly (int Column, int Row)[] Cells =
        {
            (0, 0), (1, 0), (2, 0), (0, 1), (2, 1), (0, 2), (1, 2), (2, 2)
        };

        public LightPicker()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public event Action? ValueChanged;

        public int Value
        {
            get => value;
            set
            {
                if (this.value == value) return;
                this.value = value;
                Invalidate();
            }
        }

        private Rectangle CellRect(int index)
        {
            (int column, int row) = Cells[index];
            int size = Math.Min(Width, Height) / 3;
            return new Rectangle(column * size, row * size, size, size);
        }

        private int IndexAt(Point point)
        {
            for (int i = 0; i < Cells.Length; i++)
            {
                if (CellRect(i).Contains(point)) return i;
            }
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Palette p = Theme.P;
            Graphics g = e.Graphics;
            Dpi.Smooth(g);
            Color backdrop = Dpi.BackdropOf(this);
            g.Clear(backdrop);

            int size = Math.Min(Width, Height) / 3;
            var middle = new Rectangle(size, size, size, size);
            using (GraphicsPath path = Dpi.Rounded(Rectangle.Inflate(middle, -3, -3), 3))
            using (var brush = new SolidBrush(Theme.Blend(backdrop, p.Muted, 0.55f)))
                g.FillPath(brush, path);

            for (int i = 0; i < Cells.Length; i++)
            {
                Rectangle cell = Rectangle.Inflate(CellRect(i), -4, -4);
                bool on = i == value;
                using GraphicsPath path = Dpi.Rounded(cell, 4);
                using var fill = new SolidBrush(on ? p.Accent : i == hot ? Theme.Blend(backdrop, p.Muted, 0.5f) : Theme.Blend(backdrop, p.Border, 0.9f));
                g.FillPath(fill, path);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int index = IndexAt(e.Location);
            if (index != hot)
            {
                hot = index;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hot = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int index = IndexAt(e.Location);
            if (e.Button == MouseButtons.Left && index >= 0 && index != value)
            {
                value = index;
                Invalidate();
                ValueChanged?.Invoke();
            }
            base.OnMouseDown(e);
        }
    }
}
