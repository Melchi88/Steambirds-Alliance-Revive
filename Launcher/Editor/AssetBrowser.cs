using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The whole picker, as a control that a window or a tab can hold: a filter box, a filter by kind, the - and + that change the size
// of the tiles (Ctrl + the wheel and the + and - keys do too), the tiles, the line under them and, for a catalog with sections, the
// tree of areas on the left (or, in the compact form that fits a narrow tab, a drop-down of them over the tiles).
// AssetPickerForm holds one in a window; the Enemy AI tab holds one docked on its left.
internal sealed class AssetBrowser : UserControl
{
    private sealed class Section
    {
        public string[] Path = Array.Empty<string>();
        public string Text = "";
        public override string ToString() => Text;
    }

    private readonly AssetCatalog catalog;
    private readonly bool multi;
    private readonly bool compact;
    private readonly AssetGrid grid;
    private readonly Label status;
    private const int StatusMinHeight = 46;
    private readonly ThemedTextBox filter;
    private readonly ThemedComboBox? kindBox;
    private readonly ThemedComboBox? sectionBox;
    private readonly TreeView? tree;
    private readonly List<string> picked = new List<string>();
    private readonly string emptyText;
    private string hint = "";
    private bool filling;

    public AssetBrowser(AssetCatalog catalog, bool multi, bool compact, string emptyText = "")
    {
        this.catalog = catalog;
        this.multi = multi;
        this.compact = compact;
        this.emptyText = emptyText;
        Dock = DockStyle.Fill;

        grid = new AssetGrid(catalog, multi) { Dock = DockStyle.Fill };
        filter = new ThemedTextBox { Dock = DockStyle.Fill, PlaceholderText = L.T(catalog.FilterHint) };
        // A narrow panel cuts the hint: the pointer on the box shows it whole, or what the filter looks in.
        ThemedButton.SharedTip.SetToolTip(filter, L.T(catalog.FilterTip.Length > 0 ? catalog.FilterTip : catalog.FilterHint));
        status = new Label { Dock = DockStyle.Bottom, Height = StatusMinHeight, AutoSize = false, Padding = new Padding(6, 4, 6, 2) };
        Ui.SetRole(status, TextRole.Muted);
        // The line under the pictures grows to fit its text: a longer translation in a narrow panel takes a third line instead of
        // being cut.
        status.TextChanged += (_, _) => FitStatus();
        SizeChanged += (_, _) => FitStatus();

        var top = new Panel { Dock = DockStyle.Top, Height = 30 };
        ThemedButton bigger = Ui.Button("+", (_, _) => grid.ChangeZoom(1));
        ThemedButton smaller = Ui.Button("-", (_, _) => grid.ChangeZoom(-1));
        foreach (ThemedButton button in new[] { bigger, smaller })
        {
            button.AutoSize = false;
            button.Dock = DockStyle.Right;
            button.Width = 28;
            button.TabStop = false;
        }
        top.Controls.Add(bigger);
        top.Controls.Add(smaller);
        if (catalog.KindOf != null)
        {
            kindBox = new ThemedComboBox { Dock = DockStyle.Right, DropDownStyle = ComboBoxStyle.DropDownList, Width = compact ? 112 : 190 };
            kindBox.Items.Add(L.T("Any kind"));
            foreach ((string name, _) in catalog.KindGroups) kindBox.Items.Add(L.T(name));
            foreach (string kind in catalog.KindOrder) kindBox.Items.Add(L.T(kind));
            kindBox.SelectedIndex = 0;
            kindBox.SelectedIndexChanged += (_, _) => ApplyView();
            top.Controls.Add(kindBox);
        }
        top.Controls.Add(filter);
        // The box, the zoom buttons and the kind list line up: all as tall as the list (the box when there is none), with the
        // rest of the row as a gap under them.
        filter.AutoSize = false;
        void LineUp()
        {
            int height = kindBox?.Height ?? filter.PreferredHeight;
            var padding = new Padding(0, 0, 0, Math.Max(0, top.Height - height));
            if (top.Padding != padding) top.Padding = padding;
        }
        top.SizeChanged += (_, _) => LineUp();
        LineUp();

        grid.Chosen += name => Chosen?.Invoke(name);
        grid.Toggled += name =>
        {
            int at = picked.FindIndex(p => p.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) picked.RemoveAt(at);
            else picked.Add(name);
            grid.SetSelected(picked);
            ShowInfo(name);
        };
        grid.HotChanged += ShowInfo;
        grid.ZoomChanged += () => ShowInfo(null);
        filter.TextChanged += (_, _) =>
        {
            ApplyView();
            ShowInfo(null);
        };
        filter.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Down)
            {
                e.SuppressKeyPress = true;
                grid.FocusFirst();
            }
            else if (e.KeyCode == Keys.Enter && !multi)
            {
                e.SuppressKeyPress = true;
                string only = grid.OnlyMatch;
                if (only.Length > 0) Chosen?.Invoke(only);
            }
        };

        Controls.Add(grid);
        if (catalog.SectionOf != null && !compact)
        {
            tree = new TreeView { Dock = DockStyle.Left, Width = 230, HideSelection = false, ShowLines = false, FullRowSelect = true };
            tree.AfterSelect += (_, _) =>
            {
                if (!filling) ApplyView();
            };
            Controls.Add(tree);
        }
        Controls.Add(status);
        if (catalog.SectionOf != null && compact)
        {
            sectionBox = new ThemedComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 360 };
            sectionBox.SelectedIndexChanged += (_, _) =>
            {
                if (!filling) ApplyView();
            };
            Controls.Add(sectionBox);
        }
        Controls.Add(top);
    }

    // A tile was clicked, or Enter was pressed on the only tile left by the filter ("" = the empty choice). Single mode.
    public event Action<string>? Chosen;

    // The tile under the pointer or the keyboard changed.
    public event Action<string?>? HotChanged;

    public AssetGrid Grid => grid;
    public string FilterText => filter.Text;

    // The assets that were ticked, in the order they were ticked. Multiple mode.
    public List<string> Picked => new List<string>(picked);

    // Gives the line under the tiles the height its text needs, from two lines up to four.
    private void FitStatus()
    {
        int width = status.ClientSize.Width - status.Padding.Horizontal;
        if (width <= 0) return;
        Size need = TextRenderer.MeasureText(status.Text, status.Font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak);
        int height = Math.Clamp(need.Height + status.Padding.Vertical + 2, StatusMinHeight, StatusMinHeight * 2);
        if (status.Height != height) status.Height = height;
    }

    // What the line under the tiles says when the pointer is on none (the catalog's hint when it is empty).
    public string Hint
    {
        get => hint;
        set
        {
            hint = value;
            ShowInfo(null);
        }
    }

    public void FocusFilter() => filter.Focus();

    public void SetFilterText(string text) => filter.Text = text;

    // Scrolls to the name when the view lists it; otherwise goes to the section it sits in first.
    public void EnsureVisible(string name)
    {
        if (grid.Contains(name)) grid.ScrollToSelected();
        else SelectSectionOf(name);
    }

    // Fills the tiles: every name of "names", the ones that are chosen now, and (single mode) whether the empty choice is offered.
    public void Fill(IEnumerable<string> names, IEnumerable<string> chosen, bool allowEmpty)
    {
        List<string> all = names.ToList();
        picked.Clear();
        picked.AddRange(chosen.Where(c => c.Length > 0));
        var selected = new List<string>(chosen);
        if (!multi && allowEmpty && selected.Count == 0) selected.Add("");
        grid.Set(all, selected, allowEmpty, emptyText);
        BuildSections(all);
        if (picked.Count == 0 && catalog.DefaultSection.Length > 0)
        {
            filling = true;
            try
            {
                if (tree != null) SelectInTree(catalog.DefaultSection);
                if (sectionBox != null) SelectInBox(catalog.DefaultSection);
            }
            finally
            {
                filling = false;
            }
            ApplyView();
        }
        else SelectSectionOf(picked.FirstOrDefault() ?? "");
        ShowInfo(null);
    }

    // The tile that is chosen now (the value of the field, or the unit the tab is showing).
    public void SetSelected(IEnumerable<string> chosen)
    {
        List<string> list = chosen.ToList();
        picked.Clear();
        picked.AddRange(list.Where(c => c.Length > 0));
        grid.SetSelected(list);
    }

    public void ClearPicked()
    {
        picked.Clear();
        grid.SetSelected(picked);
        ShowInfo(null);
    }

    // Goes to the section a name sits in and scrolls to it.
    public void SelectSectionOf(string name)
    {
        if (catalog.SectionOf != null && name.Length > 0)
        {
            string[] path = catalog.SectionOf(name);
            filling = true;
            try
            {
                if (tree != null) SelectInTree(path);
                if (sectionBox != null) SelectInBox(path);
            }
            finally
            {
                filling = false;
            }
            ApplyView();
        }
        grid.ScrollToSelected();
    }

    // ------------------------------------------------------------------ sections

    // Every path the catalog knows with how many names are under it: the two levels of SectionOf.
    private List<(string[] Path, int Count)> Paths(List<string> names)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string[]>();
        foreach (string name in names)
        {
            string[] path = catalog.SectionOf!(name);
            for (int depth = 1; depth <= Math.Min(2, path.Length); depth++)
            {
                string key = string.Join("|", path.Take(depth));
                if (!counts.ContainsKey(key)) order.Add(path.Take(depth).ToArray());
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }
        IEnumerable<string[]> tops = order.Where(p => p.Length == 1);
        var sorted = new List<(string[] Path, int Count)>();
        var first = catalog.SectionOrder.ToList();
        foreach (string[] top in tops.OrderBy(p => first.IndexOf(p[0]) < 0 ? int.MaxValue : first.IndexOf(p[0])).ThenBy(p => p[0], StringComparer.OrdinalIgnoreCase))
        {
            sorted.Add((top, counts[top[0]]));
            foreach (string[] child in order.Where(p => p.Length == 2 && p[0].Equals(top[0], StringComparison.OrdinalIgnoreCase)).OrderBy(p => p[1], StringComparer.OrdinalIgnoreCase))
                sorted.Add((child, counts[string.Join("|", child)]));
        }
        return sorted;
    }

    private void BuildSections(List<string> names)
    {
        if (catalog.SectionOf == null) return;
        List<(string[] Path, int Count)> paths = Paths(names);
        filling = true;
        try
        {
            if (tree != null)
            {
                tree.BeginUpdate();
                tree.Nodes.Clear();
                tree.Nodes.Add(new TreeNode(L.T("All") + "  (" + names.Count + ")") { Tag = Array.Empty<string>() });
                TreeNode? area = null;
                foreach ((string[] path, int count) in paths)
                {
                    var node = new TreeNode(catalog.SectionText(path[^1]) + "  (" + count + ")") { Tag = path };
                    if (path.Length == 1)
                    {
                        tree.Nodes.Add(node);
                        area = node;
                    }
                    else area?.Nodes.Add(node);
                }
                tree.SelectedNode = tree.Nodes[0];
                tree.EndUpdate();
            }
            if (sectionBox != null)
            {
                sectionBox.Items.Clear();
                sectionBox.Items.Add(new Section { Path = Array.Empty<string>(), Text = L.T("All") + "  (" + names.Count + ")" });
                foreach ((string[] path, int count) in paths)
                    sectionBox.Items.Add(new Section { Path = path, Text = (path.Length > 1 ? "     " : "") + catalog.SectionText(path[^1]) + "  (" + count + ")" });
                sectionBox.SelectedIndex = 0;
            }
        }
        finally
        {
            filling = false;
        }
    }

    private void SelectInTree(string[] path)
    {
        if (tree == null) return;
        foreach (TreeNode area in tree.Nodes)
        {
            if (area.Tag is not string[] a || a.Length == 0 || path.Length == 0 || !a[0].Equals(path[0], StringComparison.OrdinalIgnoreCase)) continue;
            foreach (TreeNode leaf in area.Nodes)
            {
                if (leaf.Tag is string[] l && l.Length > 1 && path.Length > 1 && l[1].Equals(path[1], StringComparison.OrdinalIgnoreCase))
                {
                    area.Expand();
                    tree.SelectedNode = leaf;
                    return;
                }
            }
            tree.SelectedNode = area;
            return;
        }
    }

    private void SelectInBox(string[] path)
    {
        if (sectionBox == null) return;
        int best = 0;
        for (int i = 1; i < sectionBox.Items.Count; i++)
        {
            if (sectionBox.Items[i] is not Section section) continue;
            string[] p = section.Path;
            if (p.Length > path.Length || p.Length == 0) continue;
            bool same = true;
            for (int k = 0; k < p.Length; k++) same &= p[k].Equals(path[k], StringComparison.OrdinalIgnoreCase);
            if (same && (best == 0 || (sectionBox.Items[best] is Section chosen && p.Length >= chosen.Path.Length))) best = i;
        }
        sectionBox.SelectedIndex = best;
    }

    // ------------------------------------------------------------------ views

    private string[] SelectedPath => tree?.SelectedNode?.Tag as string[] ?? (sectionBox?.SelectedItem as Section)?.Path ?? Array.Empty<string>();

    // Shows what the left list, the kind and the filter box ask for: inside one group the tiles are under the kind headings, over several
    // under the name of the group. A word in the filter box is looked for in every group.
    private void ApplyView()
    {
        string[] path = SelectedPath;
        AssetCatalog c = catalog;
        int pick = kindBox != null ? kindBox.SelectedIndex - 1 : -1;
        Func<string, bool>? kindGroup = pick >= 0 && pick < c.KindGroups.Length ? c.KindGroups[pick].Match : null;
        pick -= c.KindGroups.Length;
        string kind = pick >= 0 && pick < c.KindOrder.Length ? c.KindOrder[pick] : "";
        bool searching = filter.Text.Trim().Length > 0;
        Func<string, bool> include = name =>
        {
            if (c.SectionOf != null && path.Length > 0 && !searching)
            {
                string[] mine = c.SectionOf(name);
                if (mine.Length < path.Length) return false;
                for (int i = 0; i < path.Length; i++)
                    if (!string.Equals(mine[i], path[i], StringComparison.OrdinalIgnoreCase)) return false;
            }
            if (kindGroup != null) return kindGroup(name);
            return kind.Length == 0 || (c.KindOf != null && c.KindOf(name) == kind);
        };
        if (c.SectionOf != null)
        {
            bool leaf = path.Length > 1 || (path.Length == 1 && !AreaHasGrounds(path[0]));
            if (leaf && !searching && c.KindOf != null) grid.SetView(filter.Text, include, c.KindOf, c.KindOrder);
            else grid.SetView(filter.Text, include, name => c.SectionOf(name).LastOrDefault() ?? "", Array.Empty<string>(), c.SectionsTranslated);
        }
        else
        {
            grid.SetView(filter.Text, include, c.GroupOf, c.GroupOrder, c.SectionsTranslated);
        }
    }

    // Whether the area has grounds under it in the list on the left.
    private bool AreaHasGrounds(string area)
    {
        if (tree != null)
            return tree.Nodes.Cast<TreeNode>().Any(n => n.Tag is string[] a && a.Length == 1 && a[0].Equals(area, StringComparison.OrdinalIgnoreCase) && n.Nodes.Count > 0);
        if (sectionBox != null)
            return sectionBox.Items.Cast<Section>().Any(s => s.Path.Length == 2 && s.Path[0].Equals(area, StringComparison.OrdinalIgnoreCase));
        return false;
    }

    // The line under the tiles: the name and details of the tile under the pointer, or what to do.
    private void ShowInfo(string? name)
    {
        HotChanged?.Invoke(name);
        if (name != null && name.Length > 0)
        {
            status.Text = catalog.Info(name);
            return;
        }
        if (name != null && name.Length == 0)
        {
            status.Text = emptyText;
            return;
        }
        string zoomTip = " " + L.T("Ctrl + wheel or + and - change the size, down to a list.");
        if (!catalog.HasPictures())
        {
            status.Text = L.T(catalog.NoPicturesHint);
            return;
        }
        if (hint.Length > 0)
        {
            status.Text = hint + zoomTip;
            return;
        }
        status.Text = (multi
            ? L.F("{0} chosen. Click a piece to tick or untick it, then press OK.", picked.Count)
            : L.T("Click one to pick it. Move with the arrow keys and press Enter, or type to filter.")) + zoomTip;
    }

    // Ctrl + + and Ctrl + - work from the filter box too.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if ((keyData & Keys.Control) != 0)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key is Keys.Add or Keys.Oemplus)
            {
                grid.ChangeZoom(1);
                return true;
            }
            if (key is Keys.Subtract or Keys.OemMinus)
            {
                grid.ChangeZoom(-1);
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
