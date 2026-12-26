using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.UI;

// "Pick products": the window every place of the Store page uses to choose products of the game's stores (the Sales tab, the Include and
// Exclude lists of the shelves). The products are cards (StoreProductCard) under a search box and one pill per category (the section of the
// General Store that holds them, with how many it has), so the choice is made by looking, not by reading ids:
//  - click a card (or press Space) to pick it, click again to drop it; double-click (or Enter) takes that one;
//  - the arrow keys move between cards, Down from the search box goes to the first card;
//  - Ctrl+A picks everything the filter shows; the footer says how many are picked and adds them.
// A product the host has switched off ("Sold" unticked in Prices and products) is drawn pale and tagged "Not sold".
internal sealed class StoreProductPickerForm : Form
{
    private readonly GameConfig data;
    private readonly StoreRules rules;
    private readonly Func<GameConfig.StoreProduct, string>? tagOf;
    private readonly ThemedTextBox search;
    private readonly FilterPills pills;
    private readonly FlowLayoutPanel cardsPanel;
    private readonly Label count;
    private readonly Label empty;
    private readonly ThemedButton accept;
    private readonly ThemedButton clear;
    private readonly string acceptText;
    private readonly List<StoreProductCard> cards = new List<StoreProductCard>();
    private readonly HashSet<string> picked = new HashSet<string>(StringComparer.Ordinal);
    private readonly List<string> pickOrder = new List<string>();
    private readonly bool single;

    // The ids picked, in the order they were picked (empty when the window was closed without a choice).
    public List<string> Chosen { get; } = new List<string>();

    // heading: what the window is for ("Pick the products to put on sale"). acceptText: the button, {0} is the number picked.
    // tagOf: a small note for a product ("On the list": the host has it already), or "" for none. single: one product only.
    public StoreProductPickerForm(GameConfig data, StoreRules rules, string heading, string acceptText, Func<GameConfig.StoreProduct, string>? tagOf = null, bool single = false)
    {
        this.data = data;
        this.rules = rules;
        this.tagOf = tagOf;
        this.acceptText = acceptText;
        this.single = single;

        Text = L.T("Pick products");
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        ClientSize = new Size(1160, 700);
        MinimumSize = new Size(640, 440);
        Padding = new Padding(12);

        Label title = Ui.Heading(heading);
        title.Dock = DockStyle.Top;

        search = new ThemedTextBox { Dock = DockStyle.Fill, PlaceholderText = L.T("Search name, id or tag") };
        count = Ui.Note("");
        count.Dock = DockStyle.Right;
        count.TextAlign = ContentAlignment.MiddleRight;
        count.AutoSize = false;
        count.Width = 220;
        var searchRow = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(0, 4, 0, 4) };
        searchRow.Controls.Add(search);
        searchRow.Controls.Add(count);

        pills = new FilterPills { Dock = DockStyle.Top };
        var legend = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = Padding.Empty, Padding = new Padding(0, 0, 0, 4) };
        legend.Controls.Add(LegendDot(StoreProductCard.GoldColor, L.T("gold")));
        legend.Controls.Add(LegendDot(StoreProductCard.IronColor, L.T("iron")));
        legend.Controls.Add(Ui.Note(L.T("The pictures are drawn by the launcher from the game's data (dyes and trails in their own color).")));

        cardsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(2, 6, 2, 2)
        };
        empty = Ui.Wrapping(L.T("No product matches. Clear the search or pick another category."), 600, gray: true);
        empty.Visible = false;

        accept = Ui.Primary("", (_, _) => Accept());
        clear = Ui.Button(L.T("Clear the pick"), (_, _) => ClearPick());
        ThemedButton cancel = Ui.Button(L.T("Cancel"));
        cancel.DialogResult = DialogResult.Cancel;
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
        footer.Controls.Add(cancel);
        footer.Controls.Add(accept);
        footer.Controls.Add(clear);

        // Fill first; the Top controls added later end up above it, the last one at the very top.
        Controls.Add(cardsPanel);
        Controls.Add(empty);
        Controls.Add(footer);
        Controls.Add(legend);
        Controls.Add(pills);
        Controls.Add(searchRow);
        Controls.Add(title);
        AcceptButton = null;
        CancelButton = cancel;

        BuildCards();
        BuildPills();
        search.TextChanged += (_, _) => ApplyFilter();
        search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Down && FirstVisible() is StoreProductCard first)
            {
                first.Focus();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Enter && picked.Count > 0)
            {
                Accept();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };
        pills.SelectedChanged += ApplyFilter;
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.A && !single && !search.Focused)
            {
                foreach (StoreProductCard card in cards.Where(c => c.Visible)) SetPicked(card, true);
                e.Handled = true;
            }
        };
        Shown += (_, _) => search.Focus();
        ApplyFilter();
        UpdateFooter();
        Theme.AttachWindow(this);
    }

    private static Control LegendDot(Color color, string text)
    {
        var box = new Panel { Width = 70, Height = 20, Margin = new Padding(0, 0, 8, 0) };
        box.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(color);
            e.Graphics.FillEllipse(brush, 2, 5, 9, 9);
            TextRenderer.DrawText(e.Graphics, text, box.Font, new Rectangle(16, 0, 54, 20), Theme.P.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };
        return box;
    }

    // ------------------------------------------------------------------ the cards

    private void BuildCards()
    {
        cardsPanel.SuspendLayout();
        // By shelf (the products no shelf shows come last), then by name.
        foreach (GameConfig.StoreProduct product in data.StoreProducts.OrderBy(p => p.Category.Length == 0 ? 1 : 0).ThenBy(p => p.Category, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var card = new StoreProductCard(product) { Discount = rules.DiscountFor(product.Id) };
            bool sold = !rules.Products.TryGetValue(product.Id, out StoreProductRule? rule) || rule.Enabled;
            string tag = tagOf?.Invoke(product) ?? "";
            // Why a product is not on any shelf: the game switched it off, it is pre-release (hidden by General), or the host stopped selling it.
            string reason = product.Disabled ? L.T("Disabled") : product.PreRelease && !rules.ShowPreRelease ? L.T("Pre-release") : !sold ? L.T("Not sold") : "";
            if (reason.Length > 0)
            {
                card.Dim = true;
                card.Note = reason;
                card.NoteIsWarning = true;
            }
            else if (tag.Length > 0) card.Note = tag;
            card.Toggle += c => SetPicked(c, !picked.Contains(c.Product.Id));
            card.Take += c =>
            {
                if (!picked.Contains(c.Product.Id) || picked.Count != 1)
                {
                    ClearPick();
                    SetPicked(c, true);
                }
                Accept();
            };
            card.MoveRequested += MoveFocus;
            ToolTipFor(card, product);
            cards.Add(card);
            cardsPanel.Controls.Add(card);
        }
        cardsPanel.ResumeLayout(true);
    }

    private readonly ToolTip cardTip = Ui.StyledTip(new ToolTip { AutoPopDelay = 12000, InitialDelay = 500 });

    private void ToolTipFor(StoreProductCard card, GameConfig.StoreProduct product)
    {
        string shelves = product.Category.Length > 0 ? product.Category : "-";
        cardTip.SetToolTip(card, product.Name + "\n" + L.F("Id: {0}", product.Id) + "\n" + L.F("Shelf: {0}", shelves) +
                                 (product.Tags.Count > 0 ? "\n" + L.F("Tags: {0}", string.Join(", ", product.Tags)) : ""));
    }

    private void BuildPills()
    {
        var items = new List<FilterPills.Pill> { new FilterPills.Pill("", L.T("All"), data.StoreProducts.Count) };
        foreach (IGrouping<string, GameConfig.StoreProduct> group in data.StoreProducts.Where(p => p.Category.Length > 0)
                     .GroupBy(p => p.Category).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            items.Add(new FilterPills.Pill(group.Key, group.Key, group.Count()));
        }
        pills.Set(items);
    }

    // ------------------------------------------------------------------ filter and pick

    private void ApplyFilter()
    {
        string text = search.Text.Trim();
        string category = pills.SelectedId;
        int shown = 0;
        cardsPanel.SuspendLayout();
        foreach (StoreProductCard card in cards)
        {
            GameConfig.StoreProduct product = card.Product;
            bool match = (category.Length == 0 || product.Category == category) &&
                         (text.Length == 0 || product.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
                          product.Id.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                          product.Tags.Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase)));
            card.Visible = match;
            if (match) shown++;
        }
        cardsPanel.ResumeLayout(true);
        count.Text = L.F("{0} of {1} products", shown, cards.Count);
        empty.Visible = shown == 0;
    }

    private StoreProductCard? FirstVisible() => cards.FirstOrDefault(c => c.Visible);

    private void SetPicked(StoreProductCard card, bool on)
    {
        string id = card.Product.Id;
        if (on)
        {
            if (single) ClearPick();
            if (picked.Add(id)) pickOrder.Add(id);
        }
        else if (picked.Remove(id)) pickOrder.Remove(id);
        card.Selected = on;
        UpdateFooter();
    }

    private void ClearPick()
    {
        picked.Clear();
        pickOrder.Clear();
        foreach (StoreProductCard card in cards) card.Selected = false;
        UpdateFooter();
    }

    private void UpdateFooter()
    {
        accept.Text = picked.Count == 0 ? L.F(acceptText, 0) : L.F(acceptText, picked.Count);
        accept.Enabled = picked.Count > 0;
        clear.Enabled = picked.Count > 0;
    }

    // The arrow keys: the neighbor card in the grid the visible cards make (columns = how many fit in a row).
    private void MoveFocus(StoreProductCard from, int dx, int dy)
    {
        List<StoreProductCard> visible = cards.Where(c => c.Visible).ToList();
        int at = visible.IndexOf(from);
        if (at < 0 || visible.Count == 0) return;
        int columns = Math.Max(1, Math.Max(1, cardsPanel.ClientSize.Width) / Math.Max(1, from.Width + from.Margin.Horizontal));
        int target = dx != 0 ? Math.Clamp(at + dx, 0, visible.Count - 1) : at + dy * columns;
        if (dy < 0 && target < 0)
        {
            search.Focus();
            return;
        }
        target = Math.Clamp(target, 0, visible.Count - 1);
        visible[target].Focus();
        cardsPanel.ScrollControlIntoView(visible[target]);
    }

    private void Accept()
    {
        if (picked.Count == 0) return;
        Chosen.Clear();
        Chosen.AddRange(pickOrder);
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) cardTip.Dispose();
        base.Dispose(disposing);
    }
}
