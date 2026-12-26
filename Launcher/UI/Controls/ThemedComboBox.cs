using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SteambirdsLauncher.UI;

// Combo box drawn by the launcher: flat field with a chevron, a themed list and, for the editable kind, the same frame
// around the system edit box. The mouse wheel scrolls the page instead of changing the choice by accident.
internal sealed class ThemedComboBox : ComboBox
{
    private const int WmPaint = 0x000F;
    private const int WmPrintClient = 0x0318;
    private const int WmEraseBackground = 0x0014;
    private const int WmSetRedraw = 0x000B;
    private const int WmMouseWheel = 0x020A;
    private const int WmCtlColorEdit = 0x0133;
    private const int WmCtlColorStatic = 0x0138;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ComboBoxInfo
    {
        public int Size;
        public Rect Item;
        public Rect Button;
        public int ButtonState;
        public IntPtr Combo;
        public IntPtr Edit;
        public IntPtr List;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PaintStruct
    {
        public IntPtr Hdc;
        public int Erase;
        public Rect Paint;
        public int Restore;
        public int IncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] Reserved;
    }

    [DllImport("user32.dll")]
    private static extern bool GetComboBoxInfo(IntPtr window, ref ComboBoxInfo info);

    [DllImport("user32.dll")]
    private static extern IntPtr BeginPaint(IntPtr window, ref PaintStruct paint);

    [DllImport("user32.dll")]
    private static extern bool EndPaint(IntPtr window, ref PaintStruct paint);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool InvalidateRect(IntPtr window, IntPtr rect, bool erase);

    // CB_SETCUEBANNER: the gray text the edit box of an editable combo shows while it is empty and nobody is typing in it.
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessageText(IntPtr window, int message, IntPtr wParam, string lParam);

    private const int CbSetCueBanner = 0x1703;

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;

    [DllImport("gdi32.dll")]
    private static extern int SetBkColor(IntPtr dc, int color);

    [DllImport("gdi32.dll")]
    private static extern int SetTextColor(IntPtr dc, int color);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateSolidBrush(int color);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr brush);

    private bool hover;
    private string placeholder = "";
    private IntPtr editBrush;
    private int editBrushColor = -1;
    private Func<string, int, Image?>? itemImage;
    private int choiceImageSize = 24;
    private bool stretchChoiceImage;

    public ThemedComboBox()
    {
        FlatStyle = FlatStyle.Flat;
        SetRowHeight(LogicalToDeviceUnits(20));
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
    }

    // The hint of an empty box: what empty means ("(none)", "(type or pick)"). The editable kind shows it as the gray cue of its edit box,
    // until the box gets the focus or a text; the list kind draws it in place of the text of its empty choice, in the closed box and in the list.
    public string Placeholder
    {
        get => placeholder;
        set
        {
            placeholder = value ?? "";
            ApplyPlaceholder();
        }
    }

    private void ApplyPlaceholder()
    {
        if (!IsHandleCreated) return;
        if (DropDownStyle == ComboBoxStyle.DropDown) SendMessageText(Handle, CbSetCueBanner, IntPtr.Zero, placeholder);
        else Invalidate();
    }

    // A picture drawn before the text of every choice (the choice id, size in pixels -> picture; null = no room for one).
    // When the row is an IChoiceId, the id is passed, not the label. The rows are taller while it is set.
    public Func<string, int, Image?>? ItemImage
    {
        get => itemImage;
        set
        {
            itemImage = value;
            ApplyRowHeight();
        }
    }

    // The picture is stretched to the full height of the row (the color palette). Other pictures keep their shape.
    public bool StretchChoiceImage
    {
        get => stretchChoiceImage;
        set
        {
            stretchChoiceImage = value;
            ApplyRowHeight();
        }
    }

    // Side of the picture in device-independent pixels. The row grows with it.
    // A stretched picture (the color palette) uses this as the whole row, the same height as a thumbnail row.
    public int ChoiceImageSize
    {
        get => choiceImageSize;
        set
        {
            choiceImageSize = Math.Clamp(value, 16, 160);
            ApplyRowHeight();
        }
    }

    private void ApplyRowHeight()
    {
        int row = itemImage == null ? 20 : choiceImageSize + (stretchChoiceImage ? 0 : 12);
        int height = LogicalToDeviceUnits(row);
        SetRowHeight(height);
        if (stretchChoiceImage)
        {
            MinimumSize = new Size(120, height);
            Height = height;
        }
    }

    // The height of a row, with the rows drawn by this control. Setting ItemHeight on a combo box that is already owner-drawn makes Windows Forms create its
    // window at once (about 10 ms each, and a form has dozens of them), so it is set while the drawing is still the default one, which costs nothing.
    private void SetRowHeight(int height)
    {
        if (IsHandleCreated)
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = height;
            return;
        }
        DrawMode = DrawMode.Normal;
        ItemHeight = height;
        DrawMode = DrawMode.OwnerDrawFixed;
    }

    private int ImageSize => Dpi.Px(this, choiceImageSize);

    // Draws the picture of a choice inside "slot" and returns the width it used (0 = none).
    // The id a picture is looked up by. A labeled row keeps its id separate from the text it shows.
    private static string ChoiceKey(object? item, string text) => item is IChoiceId labeled ? labeled.Id : text;

    private int DrawChoiceImage(Graphics g, string text, Rectangle slot)
    {
        if (text.Length == 0) return 0;
        Image? image = itemImage?.Invoke(text, ImageSize);
        if (image == null) return 0;
        int x = slot.X + Dpi.Px(this, 4);
        if (stretchChoiceImage)
        {
            // Fill the row from top to bottom. The width stays a strip, so the bands stay readable.
            int height = Math.Max(1, slot.Height);
            int width = Dpi.Px(this, 168);
            var saved = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(image, new Rectangle(x, slot.Y, width, height));
            g.InterpolationMode = saved;
            return width + Dpi.Px(this, 8);
        }
        int size = ImageSize;
        g.DrawImage(image, x, slot.Y + (slot.Height - size) / 2, size, size);
        return size + Dpi.Px(this, 6);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmCtlColorEdit || m.Msg == WmCtlColorStatic)
        {
            ColorEdit(ref m);
            return;
        }
        if (m.Msg == WmMouseWheel && !DroppedDown && Parent != null)
        {
            SendMessage(Parent.Handle, m.Msg, m.WParam, m.LParam);
            return;
        }
        if (m.Msg == WmEraseBackground)
        {
            m.Result = (IntPtr)1;
            return;
        }
        if (m.Msg == WmPrintClient && m.WParam != IntPtr.Zero)
        {
            // A picture of the window (Control.DrawToBitmap, the launcher's own self-test) asks the control to paint itself into a given
            // device context: answer with the same painting, not the system's white box. The edit box is a child and prints itself.
            using var g = Graphics.FromHdc(m.WParam);
            PaintField(g);
            return;
        }
        if (m.Msg == WmPaint)
        {
            var paint = new PaintStruct { Reserved = new byte[32] };
            IntPtr dc = BeginPaint(Handle, ref paint);
            try
            {
                using var g = Graphics.FromHdc(dc);
                PaintField(g);
            }
            finally
            {
                EndPaint(Handle, ref paint);
            }
            return;
        }
        base.WndProc(ref m);
    }

    private void PaintField(Graphics g)
    {
        // An editable box that nobody is typing in does not keep a blue selection.
        if (DropDownStyle == ComboBoxStyle.DropDown && !Focused && SelectionLength != 0) Select(0, 0);

        Theme.Palette p = Theme.P;
        Dpi.Smooth(g);
        Color backdrop = Dpi.BackdropOf(this);
        Color fill = Enabled ? p.Input : Theme.Blend(backdrop, p.Input, 0.25f);
        Color border = !Enabled ? Theme.Blend(backdrop, p.Border, 0.3f)
            : DroppedDown || Focused ? p.Accent : hover ? p.BorderStrong : p.Border;
        Color fore = Enabled ? p.Text : Theme.Blend(backdrop, p.Muted, 0.4f);

        Rectangle all = ClientRectangle;
        Region? saved = null;
        if (DropDownStyle == ComboBoxStyle.DropDown)
        {
            // The edit box paints itself: keep out of its area.
            var info = new ComboBoxInfo { Size = Marshal.SizeOf<ComboBoxInfo>() };
            if (GetComboBoxInfo(Handle, ref info) && info.Edit != IntPtr.Zero)
            {
                saved = g.Clip;
                var item = new Rectangle(info.Item.Left, info.Item.Top, info.Item.Right - info.Item.Left, info.Item.Bottom - info.Item.Top);
                g.SetClip(item, CombineMode.Exclude);
            }
        }

        g.Clear(backdrop);
        var bounds = new Rectangle(0, 0, all.Width - 1, all.Height - 1);
        using (GraphicsPath path = Dpi.Rounded(bounds, Dpi.Px(this, 4)))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(border))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        int arrowWidth = Dpi.Px(this, 24);
        if (DropDownStyle == ComboBoxStyle.DropDownList)
        {
            string text = SelectedItem != null ? GetItemText(SelectedItem) ?? "" : Text;
            int pictureWidth = DrawChoiceImage(g, ChoiceKey(SelectedItem, text), new Rectangle(0, 0, all.Width, all.Height));
            var textBounds = new Rectangle(Dpi.Px(this, 8) + pictureWidth, 0, Math.Max(0, all.Width - arrowWidth - Dpi.Px(this, 8) - pictureWidth), all.Height);
            // The closed box shows the short text of a row that has one; the open list shows the whole line.
            if (SelectedItem is IChoiceId { ClosedText: { Length: > 0 } closed }) text = closed;
            // An empty choice says what empty means, in the muted color of a hint.
            bool blank = text.Length == 0 && placeholder.Length > 0;
            TextRenderer.DrawText(g, blank ? placeholder : text, Font, textBounds, blank ? (Enabled ? p.Muted : fore) : fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        // Chevron.
        float cx = all.Width - arrowWidth / 2f - 1;
        float cy = all.Height / 2f;
        float half = Dpi.Px(this, 4f);
        using (var chevron = new Pen(Enabled ? (hover || DroppedDown ? p.Text : p.Muted) : fore, Math.Max(1.5f, Dpi.Px(this, 1.6f)))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        })
        {
            g.DrawLines(chevron, new[] { new PointF(cx - half, cy - half / 2), new PointF(cx, cy + half / 2), new PointF(cx + half, cy - half / 2) });
        }

        if (saved != null) g.Clip = saved;
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        Theme.Palette p = Theme.P;
        bool selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
        Color back = selected ? p.Selection : p.Input;
        Color fore = selected ? p.SelectionText : p.Text;
        using (var brush = new SolidBrush(back)) e.Graphics.FillRectangle(brush, e.Bounds);
        string text = GetItemText(Items[e.Index]) ?? "";
        int pictureWidth = DrawChoiceImage(e.Graphics, ChoiceKey(Items[e.Index], text), e.Bounds);
        Rectangle textBounds = new Rectangle(e.Bounds.X + Dpi.Px(this, 8) + pictureWidth, e.Bounds.Y, e.Bounds.Width - Dpi.Px(this, 12) - pictureWidth, e.Bounds.Height);
        // The empty row of a list box says what choosing it means (the editable kind keeps its blank row: its hint is the box's own).
        bool blank = text.Length == 0 && placeholder.Length > 0 && DropDownStyle == ComboBoxStyle.DropDownList;
        TextRenderer.DrawText(e.Graphics, blank ? placeholder : text, Font, textBounds, blank && !selected ? p.Muted : fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        // The items go into the native box one message at a time, and a box does work for each one (repainting, telling the system's
        // accessibility): on some PCs that is a few milliseconds an item, and a page of forms holds hundreds. The box paints once at the end.
        SendMessage(Handle, WmSetRedraw, IntPtr.Zero, IntPtr.Zero);
        try
        {
            base.OnHandleCreated(e);
        }
        finally
        {
            SendMessage(Handle, WmSetRedraw, (IntPtr)1, IntPtr.Zero);
        }
        Invalidate();
        // The system style paints the edit white with black text. Without it, the field uses the theme colors.
        NativeTheme.Strip(Handle);
        StripEdit();
        ApplyPlaceholder();
        // An editable box starts with its text selected in the system's blue: clear it until the user clicks in.
        BeginInvoke(new Action(() =>
        {
            if (!IsDisposed && !Focused && DropDownStyle == ComboBoxStyle.DropDown) SelectionLength = 0;
        }));
    }

    // The editable kind is a child text box. It asks its parent (this combo) for colors; answer with the theme.
    private void ColorEdit(ref Message m)
    {
        Theme.Palette p = Theme.P;
        Color backdrop = Dpi.BackdropOf(this);
        Color back = Enabled ? p.Input : Theme.Blend(backdrop, p.Input, 0.35f);
        Color fore = Enabled ? p.Text : Theme.Blend(backdrop, p.Muted, 0.65f);
        int rgb = ColorTranslator.ToWin32(back);
        SetBkColor(m.WParam, rgb);
        SetTextColor(m.WParam, ColorTranslator.ToWin32(fore));
        if (editBrush == IntPtr.Zero || editBrushColor != rgb)
        {
            if (editBrush != IntPtr.Zero) DeleteObject(editBrush);
            editBrush = CreateSolidBrush(rgb);
            editBrushColor = rgb;
        }
        m.Result = editBrush;
    }

    private void StripEdit()
    {
        var info = new ComboBoxInfo { Size = Marshal.SizeOf<ComboBoxInfo>() };
        if (GetComboBoxInfo(Handle, ref info) && info.Edit != IntPtr.Zero)
        {
            NativeTheme.Strip(info.Edit);
            InvalidateRect(info.Edit, IntPtr.Zero, true);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && editBrush != IntPtr.Zero)
        {
            DeleteObject(editBrush);
            editBrush = IntPtr.Zero;
        }
        base.Dispose(disposing);
    }

    // Text set by code selects itself in the system's blue even without the focus: clear it unless the user is in the box.
    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        ClearIdleSelection();
    }

    private void ClearIdleSelection()
    {
        if (DropDownStyle != ComboBoxStyle.DropDown || !IsHandleCreated) return;
        BeginInvoke(new Action(() =>
        {
            if (!IsDisposed && !Focused) Select(0, 0);
        }));
    }

    protected override void OnDropDown(EventArgs e)
    {
        base.OnDropDown(e);
        // The drop-down list is a window of its own: it gets the dark scroll bar too.
        var info = new ComboBoxInfo { Size = Marshal.SizeOf<ComboBoxInfo>() };
        if (GetComboBoxInfo(Handle, ref info) && info.List != IntPtr.Zero) NativeTheme.StyleHandle(info.List);
        Invalidate();
        // A wide list (long lines) opened by a box at the right edge of the screen would be cut: move it back inside.
        if (DropDownWidth > Width) BeginInvoke(new Action(KeepListOnScreen));
    }

    // Moves the open list left until its right edge is on the screen (it opens under the left edge of the box).
    private void KeepListOnScreen()
    {
        if (IsDisposed || !IsHandleCreated || !DroppedDown) return;
        var info = new ComboBoxInfo { Size = Marshal.SizeOf<ComboBoxInfo>() };
        if (!GetComboBoxInfo(Handle, ref info) || info.List == IntPtr.Zero || !GetWindowRect(info.List, out Rect list)) return;
        Rectangle area = Screen.FromControl(this).WorkingArea;
        int width = list.Right - list.Left;
        if (list.Right <= area.Right) return;
        int boxRight = PointToScreen(new Point(Width, 0)).X;
        int left = Math.Max(area.Left, Math.Min(boxRight, area.Right) - width);
        SetWindowPos(info.List, IntPtr.Zero, left, list.Top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
    }

    protected override void OnDropDownClosed(EventArgs e)
    {
        base.OnDropDownClosed(e);
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
        ClearIdleSelection();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
        if (IsHandleCreated) StripEdit();
    }
}

// A combo row whose shown text is not the id the picture and the file use.
internal interface IChoiceId
{
    string Id { get; }

    // A shorter text for the closed box, when the row's own text is a long line (a territory with its pieces and where it comes from).
    string? ClosedText => null;
}
