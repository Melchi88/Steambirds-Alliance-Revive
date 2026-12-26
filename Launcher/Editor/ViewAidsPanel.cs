using System.Drawing.Drawing2D;
using System.Globalization;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// "Grids and guides": every setting of ViewAids in two columns (the grid on the left, guides and snapping on the right)
// and a row of presets below. It sits inside a drop-down (the View menu and the options button of the bar over the map),
// so the map behind it changes while a setting is picked.
internal sealed class ViewAidsPanel : Control
{
    private const int ColumnWidth = 330;
    private const int Gap = 26;
    private const int Edge = 16;
    private const int Half = 170;

    private static readonly Color[] Swatches =
    {
        Color.Empty, Color.White, Color.Black, Color.FromArgb(0, 200, 255), Color.FromArgb(248, 186, 36), Color.FromArgb(232, 72, 190)
    };
    private static readonly string[] SwatchNames = { "Automatic (follows the theme)", "White", "Black", "Cyan", "Amber", "Magenta" };

    private readonly ViewAids aids;
    private readonly ToolTip tips;
    private readonly MapCanvas canvas;
    private readonly List<Action> loaders = new List<Action>();
    private readonly List<(string Text, int X, int Y, bool Heading, bool Muted, Func<bool>? Live)> texts =
        new List<(string, int, int, bool, bool, Func<bool>?)>();
    private readonly ThemedButton removeGuides;
    private bool loading;

    public ViewAidsPanel(ViewAids aids, MapCanvas canvas, ToolTip tips)
    {
        this.aids = aids;
        this.canvas = canvas;
        this.tips = tips;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.P.Input;
        Font = Control.DefaultFont;

        int left = Edge, right = Edge + ColumnWidth + Gap;

        // ---------------------------------------------------------------- the grid
        int y = 10;
        Heading("Grid", left, y);
        y += 28;
        Check("Show the grid", "Switches every grid line on or off.", "G", left, y, () => aids.GridOn, v => aids.GridOn = v);
        y += 30;
        Caption("Lines at", left, y + 2, () => aids.GridOn);
        y += 22;
        Check("Tiles (12 u)", "A line at every floor tile.", null, left, y, () => aids.TileLines, v => aids.TileLines = v, () => aids.GridOn);
        Check("Half tiles (6 u)", "A line at every half tile: where floor pieces go.", null, left + Half, y, () => aids.HalfLines, v => aids.HalfLines = v, () => aids.GridOn);
        y += 27;
        Check("Wall cells (3 u)", "A line at every wall cell, so the grid follows the walls. The wall and gate tools show it by themselves when zoomed in.", null,
            left, y, () => aids.CellLines, v => aids.CellLines = v, () => aids.GridOn);
        Check("Snap step", "A line at every step objects snap to (Snapping, on the right). Left out when zoomed too far out to tell the lines apart.", null,
            left + Half, y, () => aids.SnapLines, v => aids.SnapLines = v, () => aids.GridOn);
        y += 34;
        Caption("Covers", left, y + 6, () => aids.GridOn);
        Choice(new[] { "Everywhere", "Floor", "Open floor" }, new[]
            {
                "The grid over the whole view.", "The grid only where there is floor.", "The grid only on open floor: it stops at the walls, so it shows the shape of the room."
            }, left + 78, y, () => (int)aids.Coverage, v => aids.Coverage = (GridCoverage)v, () => aids.GridOn);
        y += 34;
        Caption("Drawn as", left, y + 6, () => aids.GridOn);
        Choice(new[] { "Lines", "Dashes", "Dots" }, new[] { "Solid lines.", "Dashed lines.", "Only a dot where two lines cross: the least busy." },
            left + 78, y, () => (int)aids.Style, v => aids.Style = (GridLineStyle)v, () => aids.GridOn);
        y += 34;
        Caption("Color", left, y + 4, () => aids.GridOn);
        var swatches = new SwatchRow(tips) { Bounds = new Rectangle(S(left + 78), S(y), S(6 * 30), S(26)) };
        swatches.Picked += index =>
        {
            aids.Color = (GridColor)index;
            aids.Commit();
        };
        Controls.Add(swatches);
        loaders.Add(() =>
        {
            swatches.Value = (int)aids.Color;
            swatches.Enabled = aids.GridOn;
        });
        y += 32;
        Caption("Strength", left, y + 5, () => aids.GridOn);
        var strength = new ValueSlider { Minimum = 5, Maximum = 100, Format = v => v + "%", WidestText = "100%", Bounds = new Rectangle(S(left + 70), S(y), S(ColumnWidth - 70), S(28)) };
        strength.ValueChanged += () =>
        {
            aids.Strength = strength.Value;
            aids.Touch();
        };
        strength.Released += aids.Commit;
        tips.SetToolTip(strength, L.T("How strong the grid lines are."));
        Controls.Add(strength);
        loaders.Add(() =>
        {
            strength.Value = aids.Strength;
            strength.Enabled = aids.GridOn;
        });
        y += 34;
        Caption("Heavy line", left, y + 6, () => aids.GridOn);
        Choice(ViewAids.HeavyEvery.Select(n => n == 0 ? "Off" : n.ToString()).ToArray(),
            ViewAids.HeavyEvery.Select(n => n == 0 ? "No heavier lines." : "A heavier line every few tiles, to count distances.").ToArray(),
            left + 78, y, () => Array.IndexOf(ViewAids.HeavyEvery, aids.Heavy), v => aids.Heavy = ViewAids.HeavyEvery[v], () => aids.GridOn);
        y += 36;
        Check("Tile numbers", "Writes the two numbers of each tile in its corner (when zoomed in).", null, left, y, () => aids.TileNumbers, v => aids.TileNumbers = v);
        int bottomLeft = y + 30;

        // ---------------------------------------------------------------- guides
        y = 10;
        Heading("Guides", right, y);
        y += 28;
        Check("Rulers", "Rulers along the top and the left. Drag out of one to make a guide.", "R", right, y, () => aids.Rulers, v => aids.Rulers = v);
        Check("Crosshair", "Two lines through the cursor, across the whole map.", "X", right + Half, y, () => aids.Crosshair, v => aids.Crosshair = v);
        y += 27;
        Check("My guides", "The guide lines you draw. Drag one out of the top ruler (horizontal) or the left ruler (vertical); drag it with the Select tool; right-click removes it. They are kept for each map and never written into it.", "H",
            right, y, () => aids.UserGuides, v => aids.UserGuides = v);
        Check("Lock them", "The guides cannot be moved or removed with the mouse.", null, right + Half, y, () => aids.LockGuides, v => aids.LockGuides = v, () => aids.UserGuides);
        y += 29;
        removeGuides = Ui.Button("", (_, _) =>
        {
            canvas.ClearGuides();
            Reload();
        });
        removeGuides.Compact = true;
        removeGuides.Margin = new Padding(0);
        removeGuides.Location = new Point(S(right), S(y));
        tips.SetToolTip(removeGuides, L.T("Takes every guide of this map away."));
        Controls.Add(removeGuides);
        y += 34;
        Check("Wall outline", "Traces the edge between the walls and the open floor.", null, right, y, () => aids.WallOutline, v => aids.WallOutline = v);
        Check("Center lines", "The two lines through the middle of the floor, for symmetric rooms.", null, right + Half, y, () => aids.CenterLines, v => aids.CenterLines = v);
        y += 32;
        Caption("Wall margin", right, y + 6, null);
        Choice(ViewAids.WallMargins.Select(m => m == 0 ? "Off" : m.ToString("0.#", CultureInfo.InvariantCulture)).ToArray(),
            ViewAids.WallMargins.Select(m => m == 0 ? "No margin." : "Shades the floor this close to a wall, in u: a place to keep enemies out of.").ToArray(),
            right + 86, y, () => Array.IndexOf(ViewAids.WallMargins, aids.WallMargin), v => aids.WallMargin = ViewAids.WallMargins[v], null);

        // ---------------------------------------------------------------- snapping
        y += 40;
        Heading("Snapping", right, y);
        y += 28;
        Check("Snapping on", "Placed and moved objects catch on the step and on the things chosen below. Holding Ctrl while you drag does the same as switching this off.", null,
            right, y, () => aids.SnapOn, v => aids.SnapOn = v);
        y += 29;
        Caption("Step (u)", right, y, () => aids.SnapOn);
        y += 19;
        Choice(ViewAids.SnapSteps.Select(s => s == 0 ? "Off" : s.ToString("0.##", CultureInfo.InvariantCulture)).ToArray(),
            ViewAids.SnapSteps.Select(s => s == 0 ? "Free position." : "Positions are rounded to this step, in map units (a tile is 12 u).").ToArray(),
            right, y, () => Math.Max(0, Array.IndexOf(ViewAids.SnapSteps, aids.SnapStep)), v => aids.SnapStep = ViewAids.SnapSteps[v], () => aids.SnapOn);
        y += 34;
        Check("To my guides", "Catches on your guides.", null, right, y, () => aids.SnapToGuides, v => aids.SnapToGuides = v, () => aids.SnapOn && aids.UserGuides);
        Check("To other objects", "Lines up with the other objects on screen and the corners of areas; a dashed line shows with what.", null,
            right + Half, y, () => aids.SnapToObjects, v => aids.SnapToObjects = v, () => aids.SnapOn);
        y += 27;
        Check("To wall edges", "Catches on the edge of a wall.", null, right, y, () => aids.SnapToWalls, v => aids.SnapToWalls = v, () => aids.SnapOn);
        Check("Cell middles", "The step puts objects in the middle of its cells instead of on their corners.", null,
            right + Half, y, () => aids.SnapToMiddle, v => aids.SnapToMiddle = v, () => aids.SnapOn && aids.SnapStep > 0);
        y += 30;
        texts.Add((L.T("While dragging: Shift keeps one axis, Ctrl does not snap."), right, y, false, true, null));
        int bottomRight = y + 24;

        // ---------------------------------------------------------------- presets
        int foot = Math.Max(bottomLeft, bottomRight) + 12;
        footLine = S(foot - 6);
        Caption("Presets", left, foot + 7, null);
        int x = S(left + 78);
        foreach ((string text, string tip, ViewAids.Preset preset) in new[]
        {
            ("Default", "The tile grid and rulers: how the editor starts.", ViewAids.Preset.Default),
            ("Wall work", "Wall cells on the floor, the walls outlined, snapping to wall edges.", ViewAids.Preset.Walls),
            ("Precise placement", "Lines at a 1 u step, wall cells and a crosshair.", ViewAids.Preset.Precise),
            ("Clean view", "No grid, rulers or guides: the map alone.", ViewAids.Preset.Clean)
        })
        {
            ThemedButton button = Ui.Button(L.T(text), (_, _) =>
            {
                aids.Apply(preset);
                Reload();
            });
            button.Compact = true;
            button.Margin = new Padding(0);
            button.Location = new Point(x, S(foot + 2));
            tips.SetToolTip(button, L.T(tip));
            Controls.Add(button);
            x += button.GetPreferredSize(Size.Empty).Width + S(8);
        }

        Size = new Size(Math.Max(S(Edge * 2 + ColumnWidth * 2 + Gap), x + S(Edge)), S(foot + 40));
        Reload();
    }

    private readonly int footLine;

    private int S(int value) => Dpi.Px(this, value);

    private void Heading(string text, int x, int y) => texts.Add((L.T(text), x, y, true, false, null));

    private void Caption(string text, int x, int y, Func<bool>? live) => texts.Add((L.T(text), x, y, false, false, live));

    private void Check(string text, string tip, string? key, int x, int y, Func<bool> get, Action<bool> set, Func<bool>? live = null)
    {
        var box = new ThemedCheckBox { Text = L.T(text), Location = new Point(S(x), S(y)), UseMnemonic = false };
        box.CheckedChanged += (_, _) =>
        {
            if (loading) return;
            set(box.Checked);
            aids.Commit();
            Reload();
        };
        tips.SetToolTip(box, key == null ? L.T(tip) : L.T(tip) + "\n" + L.F("Key: {0}", key));
        Controls.Add(box);
        loaders.Add(() =>
        {
            box.Checked = get();
            box.Enabled = live?.Invoke() ?? true;
            box.ForeColor = Theme.P.Text;
        });
    }

    private void Choice(string[] options, string[] help, int x, int y, Func<int> get, Action<int> set, Func<bool>? live)
    {
        // The options are words ("Off") or plain numbers (grid sizes, the heavy line every n tiles); a number has nothing to translate.
        var choice = new SegmentedSwitch(options.Select(o => double.TryParse(o, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _) ? o : L.T(o)).ToArray())
        {
            Tips = help.Select(L.T).ToArray()
        };
        choice.Location = new Point(S(x), S(y));
        choice.SelectedIndexChanged += () =>
        {
            if (loading) return;
            set(choice.SelectedIndex);
            aids.Commit();
            Reload();
        };
        Controls.Add(choice);
        loaders.Add(() =>
        {
            choice.SelectedIndex = get();
            choice.Enabled = live?.Invoke() ?? true;
        });
    }

    // The controls show what the settings are (they may have been changed by a key or a preset).
    public void Reload()
    {
        loading = true;
        BackColor = Theme.P.Input;
        foreach (Action load in loaders) load();
        int count = canvas.GuideCount;
        removeGuides.Text = count > 0 ? L.F("Remove all guides ({0})", count) : L.T("Remove all guides");
        removeGuides.Enabled = count > 0;
        loading = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        g.Clear(p.Input);
        using var bold = new Font(Font, FontStyle.Bold);
        using var pen = new Pen(p.Border);
        foreach ((string text, int x, int y, bool heading, bool muted, Func<bool>? live) in texts)
        {
            bool dim = live != null && !live();
            Color color = heading ? p.AccentText : dim ? Theme.Blend(p.Input, p.Muted, 0.5f) : muted ? p.Muted : p.Text;
            TextRenderer.DrawText(g, text, heading ? bold : Font, new Point(S(x), S(y)), color, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (!heading) continue;
            g.DrawLine(pen, S(x), S(y + 21), S(x + ColumnWidth), S(y + 21));
        }
        int middle = S(Edge + ColumnWidth + Gap / 2);
        g.DrawLine(pen, middle, S(12), middle, footLine - S(8));
        g.DrawLine(pen, S(Edge), footLine, Width - S(Edge), footLine);
    }

    // The colors of the grid as a row of round swatches.
    private sealed class SwatchRow : Control
    {
        private readonly ToolTip tips;
        private int value;
        private int hot = -1;

        public SwatchRow(ToolTip tips)
        {
            this.tips = tips;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public event Action<int>? Picked;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                Invalidate();
            }
        }

        private int Cell => Width / Swatches.Length;

        private int At(Point point) => Math.Clamp(point.X / Math.Max(1, Cell), 0, Swatches.Length - 1);

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Palette p = Theme.P;
            Graphics g = e.Graphics;
            g.Clear(Dpi.BackdropOf(this));
            Dpi.Smooth(g);
            int size = Math.Min(Cell, Height) - Dpi.Px(this, 8);
            for (int i = 0; i < Swatches.Length; i++)
            {
                var box = new Rectangle(i * Cell + (Cell - size) / 2, (Height - size) / 2, size, size);
                if (i == 0)
                {
                    // Automatic: half white, half black.
                    using var white = new SolidBrush(Color.White);
                    using var black = new SolidBrush(Color.FromArgb(30, 26, 36));
                    g.FillPie(white, box, 135, 180);
                    g.FillPie(black, box, 315, 180);
                }
                else
                {
                    using var fill = new SolidBrush(Swatches[i]);
                    g.FillEllipse(fill, box);
                }
                using (var edge = new Pen(p.BorderStrong)) g.DrawEllipse(edge, box);
                if (i != value && i != hot) continue;
                using var ring = new Pen(i == value ? p.AccentText : p.Muted, Dpi.Px(this, 2));
                g.DrawEllipse(ring, Rectangle.Inflate(box, Dpi.Px(this, 3), Dpi.Px(this, 3)));
            }
            if (Enabled) return;
            using var veil = new SolidBrush(Color.FromArgb(150, Dpi.BackdropOf(this)));
            g.FillRectangle(veil, ClientRectangle);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = At(e.Location);
            if (index == hot) return;
            hot = index;
            tips.SetToolTip(this, L.T(SwatchNames[index]));
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hot = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Value = At(e.Location);
            Picked?.Invoke(value);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }
    }
}
