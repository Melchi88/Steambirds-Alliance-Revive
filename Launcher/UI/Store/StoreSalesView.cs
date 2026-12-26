using System.Globalization;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;
using SteambirdsShared;

namespace SteambirdsLauncher.UI;

// "Sales" tab of the Store page: the Sales shelf of the General Store (the game's own section, which no build of the game ever filled, so
// what it sells is the project's; docs/stores.md). Three ways, as the host chooses:
//   Off      only what the section's Include list holds (Shelves tab).
//   Random   a new set of products every day at the sale discount, drawn from the date (Shared\Stores\SaleDraw.cs: every player sees the
//            same ones). The tab previews the next days with the same code the server runs.
//   Set      the host plans which products are on sale and when (a list of sales, each with its dates and, if it wants, its own percent).
// The percent comes off ON TOP of the store's own discount. The tab keeps stores.json's "salesMode", "salesDiscountPercent",
// "salesRandomCount" and "sales" (StoreRules).
internal sealed class StoreSalesView : UserControl
{
    private const int SegOff = 0;
    private const int SegRandom = 1;
    private const int SegSet = 2;
    private const string GeneralStore = "store_general";

    private readonly GameConfig data;
    private readonly StoreRules rules;
    private readonly Action changed;
    private readonly SegmentedSwitch modeSwitch;
    private readonly Label modeText;
    private readonly NumberBox percentBox;
    private readonly NumberBox countBox;
    private readonly Label countLabel;
    private readonly Label percentNote;
    private readonly Panel setPanel;
    private readonly Panel previewPanel;
    private readonly DataGridView grid;
    private readonly ThemedButton editButton;
    private readonly ThemedButton removeButton;
    private readonly ThemedComboBox dayBox;
    private readonly Label dayLabel;
    private readonly FlowLayoutPanel dayRow;
    private readonly Label previewTitle;
    private readonly Label previewNote;
    private readonly FlowLayoutPanel previewCards;
    private readonly System.Windows.Forms.Timer clock;
    private bool updating;

    public StoreSalesView(GameConfig data, StoreRules rules, ToolTip tip, Action changed)
    {
        this.data = data;
        this.rules = rules;
        this.changed = changed;
        Padding = new Padding(4);

        Label intro = Ui.Wrapping(L.T("The Sales shelf of the General Store. The percent comes off on top of the store's own discount (a store at 10% and a sale at 20% make 30% off)."), 880, gray: true);
        intro.Dock = DockStyle.Top;

        modeSwitch = new SegmentedSwitch(L.T("Off"), L.T("Random every day"), L.T("Set by me"));
        modeSwitch.Tips = new[]
        {
            L.T("No sales: the Sales shelf only holds what the Include list of its section says (Shelves tab)."),
            L.T("A new set of products every day, drawn from the date. The default of a new server."),
            L.T("You choose which products are on sale and when.")
        };
        modeText = Ui.Wrapping("", 880, gray: false);
        modeText.Dock = DockStyle.Top;
        modeText.Padding = new Padding(0, 4, 0, 6);

        percentBox = new NumberBox { Minimum = 0, Maximum = 100, Value = rules.SalesDiscountPercent, Width = 80, TextAlign = HorizontalAlignment.Right, Margin = new Padding(3, 4, 3, 3) };
        countBox = new NumberBox { Minimum = 1, Maximum = 4, Value = rules.SalesRandomCount, Width = 60, TextAlign = HorizontalAlignment.Right, Margin = new Padding(3, 4, 3, 3) };
        countLabel = Ui.Text(L.T("Products per day:"));
        percentNote = Ui.Note("");
        tip.SetToolTip(percentBox, L.T("Percent off for a product on sale, taken off on top of the store's discount and of the product's own discount. A sale can have its own percent."));
        tip.SetToolTip(countBox, L.T("How many products the daily pick puts on the shelf (the shelf holds four)."));
        var settings = Ui.WrapFlow(Ui.Text(L.T("Sale discount (%):")), percentBox, percentNote, countLabel, countBox);
        settings.Dock = DockStyle.Top;
        percentBox.ValueChanged += (_, _) => OnSettingsChanged();
        countBox.ValueChanged += (_, _) => OnSettingsChanged();
        modeSwitch.SelectedIndexChanged += OnModeChanged;

        // ---------------------------------------------------------------- the planned sales (mode "set")
        grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            ReadOnly = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = true,
            RowTemplate = { Height = 46 },
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
        };
        // A column is as wide as its heading needs in the language of the launcher (the text is longer in some), and never narrower than asked.
        int HeadingWidth(string heading) => TextRenderer.MeasureText(heading, Ui.BoldFont).Width + 26;
        void AddColumn(string name, string heading, int width) =>
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = heading, Width = Math.Max(width, HeadingWidth(heading)) });
        AddColumn("product", L.T("Product"), 250);
        AddColumn("from", L.T("Starts"), 120);
        AddColumn("until", L.T("Ends"), 120);
        AddColumn("percent", L.T("Sale %"), 70);
        AddColumn("price", L.T("Price on sale"), 235);
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "status", HeaderText = L.T("State"), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 190 });
        grid.CellPainting += PaintProductCell;
        grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) EditSelected();
        };
        grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete) RemoveSelected();
            else if (e.KeyCode == Keys.Enter) EditSelected();
            else return;
            e.Handled = true;
        };
        grid.SelectionChanged += (_, _) => UpdateButtons();

        ThemedButton addButton = Ui.Primary(L.T("Add products..."), (_, _) => AddProducts());
        editButton = Ui.Button(L.T("Change dates..."), (_, _) => EditSelected());
        removeButton = Ui.Button(L.T("Remove"), (_, _) => RemoveSelected());
        ThemedButton clearEnded = Ui.Button(L.T("Remove the ended ones"), (_, _) => RemoveEnded());
        var toolbar = Ui.WrapFlow(addButton, editButton, removeButton, clearEnded);
        toolbar.Dock = DockStyle.Top;

        setPanel = new Panel { Dock = DockStyle.Fill };
        setPanel.Controls.Add(Ui.Framed(grid));
        setPanel.Controls.Add(toolbar);

        // ---------------------------------------------------------------- the preview: what the shelf shows
        previewTitle = Ui.Heading("");
        previewTitle.Dock = DockStyle.Top;
        dayBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, Margin = new Padding(3, 3, 3, 3) };
        dayBox.SelectedIndexChanged += (_, _) =>
        {
            if (!updating) RebuildPreview();
        };
        dayLabel = Ui.Text(L.T("Day:"));
        dayRow = Ui.WrapFlow(dayLabel, dayBox);
        dayRow.Dock = DockStyle.Top;
        previewNote = Ui.Wrapping("", 880, gray: true);
        previewNote.Dock = DockStyle.Top;
        previewCards = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(0, 6, 0, 0) };
        previewPanel = new Panel { Dock = DockStyle.Top, Height = 210 };
        previewPanel.Controls.Add(previewNote);
        previewPanel.Controls.Add(previewCards);
        previewPanel.Controls.Add(dayRow);
        previewPanel.Controls.Add(previewTitle);

        // Fill first; the Top controls added later end up above it, the last one at the very top.
        Controls.Add(setPanel);
        Controls.Add(previewPanel);
        Controls.Add(settings);
        Controls.Add(modeText);
        Controls.Add(Wrap(modeSwitch));
        Controls.Add(intro);

        SizeChanged += (_, _) => FitPreview();
        clock = new System.Windows.Forms.Timer { Interval = 30000 };
        clock.Tick += (_, _) =>
        {
            if (Visible && modeSwitch.SelectedIndex == SegSet)
            {
                RebuildGrid();
                RebuildPreview();
            }
        };
        clock.Start();
        Disposed += (_, _) => clock.Dispose();

        updating = true;
        modeSwitch.SelectedIndex = rules.SalesMode == StoreRules.SalesRandom ? SegRandom : rules.SalesMode == StoreRules.SalesSet ? SegSet : SegOff;
        updating = false;
        ApplyMode();
    }

    private static Control Wrap(Control control)
    {
        var holder = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 4, 0, 0) };
        holder.Controls.Add(control);
        return holder;
    }

    // ------------------------------------------------------------------ mode and settings

    private void OnModeChanged()
    {
        if (updating) return;
        rules.SalesMode = modeSwitch.SelectedIndex switch { SegRandom => StoreRules.SalesRandom, SegSet => StoreRules.SalesSet, _ => StoreRules.SalesOff };
        changed();
        ApplyMode();
    }

    private void OnSettingsChanged()
    {
        if (updating) return;
        rules.SalesDiscountPercent = (int)percentBox.Value;
        rules.SalesRandomCount = (int)countBox.Value;
        changed();
        UpdateNote();
        RebuildGrid();
        RebuildPreview();
    }

    private void ApplyMode()
    {
        int mode = modeSwitch.SelectedIndex;
        modeText.Text = mode switch
        {
            SegRandom => L.T("Every day the shelf shows a few products at the sale discount, picked from the date: every player sees the same ones, a new day brings new ones and a restart changes nothing. The pick takes products from the other shelves of the General Store (not the slots and not the bundles)."),
            SegSet => L.T("You choose the products and when each one is on sale. The shelf holds four at a time. A sale can have its own percent."),
            _ => L.T("No sales. The Sales shelf of the General Store only holds what the Include list of its section says (Shelves tab).")
        };
        bool sales = mode != SegOff;
        percentBox.Parent!.Visible = sales;
        foreach (Control control in percentBox.Parent.Controls) control.Visible = sales;
        countLabel.Visible = mode == SegRandom;
        countBox.Visible = mode == SegRandom;
        setPanel.Visible = mode == SegSet;
        previewPanel.Visible = sales;
        // With a list of sales the preview sits under it; without one it follows the settings.
        previewPanel.Dock = mode == SegSet ? DockStyle.Bottom : DockStyle.Top;
        dayLabel.Visible = mode == SegRandom;
        dayBox.Visible = mode == SegRandom;
        dayRow.Visible = mode == SegRandom;
        UpdateNote();
        if (mode == SegRandom) FillDays();
        RebuildGrid();
        RebuildPreview();
    }

    private void UpdateNote()
    {
        percentNote.Text = rules.Free ? L.T("(Everything is free in this store: the percent changes nothing.)") : "";
    }

    private void FillDays()
    {
        updating = true;
        int keep = Math.Max(0, dayBox.SelectedIndex);
        dayBox.Items.Clear();
        DateTime today = DateTime.Today;
        for (int i = 0; i < 7; i++)
        {
            DateTime day = today.AddDays(i);
            string label = i == 0 ? L.T("Today") : i == 1 ? L.T("Tomorrow") : day.ToString("dddd", CultureInfo.CurrentCulture);
            dayBox.Items.Add(label + " - " + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
        dayBox.SelectedIndex = Math.Min(keep, dayBox.Items.Count - 1);
        updating = false;
    }

    // ------------------------------------------------------------------ the planned sales

    private void RebuildGrid()
    {
        updating = true;
        try
        {
            var selected = grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Tag).OfType<StoreSaleRule>().ToHashSet();
            grid.Rows.Clear();
            DateTime now = DateTime.Now;
            foreach (StoreSaleRule sale in rules.Sales.OrderBy(s => s.FromTime ?? DateTime.MinValue).ThenBy(s => s.Product, StringComparer.Ordinal))
            {
                int index = grid.Rows.Add();
                DataGridViewRow row = grid.Rows[index];
                row.Tag = sale;
                GameConfig.StoreProduct? product = data.FindStoreProduct(sale.Product);
                row.Cells["from"].Value = sale.From.Length > 0 ? sale.From : L.T("on already");
                row.Cells["until"].Value = sale.Until.Length > 0 ? sale.Until : L.T("never ends");
                int percent = sale.DiscountPercent ?? rules.SalesDiscountPercent;
                row.Cells["percent"].Value = percent + "%" + (sale.DiscountPercent.HasValue ? " *" : "");
                row.Cells["price"].Value = product == null ? "" : PriceText(product, Math.Clamp(rules.DiscountFor(product.Id) + percent, 0, 100));
                (string state, TextRole role) = StateOf(sale, product, now);
                row.Cells["status"].Value = state;
                row.Cells["status"].Style.ForeColor = Theme.ColorOf(role);
                row.Selected = selected.Contains(sale);
            }
            UpdateButtons();
        }
        finally
        {
            updating = false;
        }
    }

    private (string, TextRole) StateOf(StoreSaleRule sale, GameConfig.StoreProduct? product, DateTime now)
    {
        if (product == null) return (L.T("Unknown product"), TextRole.Bad);
        if (product.Disabled) return (L.T("Disabled in the game's store data"), TextRole.Bad);
        if (product.PreRelease && !rules.ShowPreRelease) return (L.T("Pre-release (turn it on in General)"), TextRole.Bad);
        if (rules.Products.TryGetValue(product.Id, out StoreProductRule? rule) && !rule.Enabled) return (L.T("Not sold (Prices and products)"), TextRole.Bad);
        DateTime? from = sale.FromTime, until = sale.UntilTime;
        if (until.HasValue && until.Value <= now) return (L.T("Ended"), TextRole.Muted);
        if (from.HasValue && from.Value > now) return (L.T("Planned"), TextRole.Warn);
        return (L.T("On sale now"), TextRole.Good);
    }

    private static string PriceText(GameConfig.StoreProduct product, int discount)
    {
        var parts = new List<string>();
        foreach (string currency in new[] { "gold", "iron" })
        {
            GameConfig.StorePrice? price = product.Price(currency);
            if (price == null) continue;
            int now = price.Escalating ? price.FirstUnit(discount) : price.Amount - price.Amount * discount / 100;
            parts.Add(price.Amount.ToString("N0", CultureInfo.CurrentCulture) + " > " + now.ToString("N0", CultureInfo.CurrentCulture) + " " + L.T(currency));
        }
        return string.Join("   ", parts);
    }

    // The product column: the tile of the product, its name and, under it, where the game puts it.
    private void PaintProductCell(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != 0 || e.Graphics == null || grid.Rows[e.RowIndex].Tag is not StoreSaleRule sale) return;
        e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border | DataGridViewPaintParts.SelectionBackground);
        GameConfig.StoreProduct? product = data.FindStoreProduct(sale.Product);
        int size = e.CellBounds.Height - 10;
        var tile = new Rectangle(e.CellBounds.Left + 6, e.CellBounds.Top + 5, size, size);
        bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
        Color ink = selected ? Theme.P.SelectionText : Theme.P.Text;
        if (product != null) StoreProductArt.Draw(e.Graphics, tile, product, false);
        var textArea = new Rectangle(tile.Right + 8, e.CellBounds.Top + 4, e.CellBounds.Right - tile.Right - 12, e.CellBounds.Height - 8);
        string name = product?.Name ?? sale.Product;
        TextRenderer.DrawText(e.Graphics, name, Ui.BoldFont, new Rectangle(textArea.Left, textArea.Top, textArea.Width, textArea.Height / 2 + 2), ink,
            TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        string second = product == null ? L.T("Not in the game's store data") : product.Category;
        TextRenderer.DrawText(e.Graphics, second, grid.Font, new Rectangle(textArea.Left, textArea.Top + textArea.Height / 2 + 2, textArea.Width, textArea.Height / 2 - 2),
            selected ? ink : Theme.P.Muted, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    private void UpdateButtons()
    {
        bool any = grid.SelectedRows.Count > 0;
        editButton.Enabled = any;
        removeButton.Enabled = any;
    }

    private List<StoreSaleRule> SelectedSales() =>
        grid.SelectedRows.Cast<DataGridViewRow>().OrderBy(r => r.Index).Select(r => r.Tag).OfType<StoreSaleRule>().ToList();

    private void AddProducts()
    {
        using var picker = new StoreProductPickerForm(data, rules, L.T("Pick the products to put on sale"), L.T("Choose the dates for {0} product(s)"),
            p => rules.Sales.Any(s => s.Product == p.Id) ? L.T("On the list") : "");
        if (picker.ShowDialog(FindForm()) != DialogResult.OK || picker.Chosen.Count == 0) return;
        List<string> names = picker.Chosen.Select(id => data.FindStoreProduct(id)?.Name ?? id).ToList();
        using var dates = new StoreSaleForm(names, rules.SalesDiscountPercent, null);
        if (dates.ShowDialog(FindForm()) != DialogResult.OK) return;
        foreach (string id in picker.Chosen)
            rules.Sales.Add(new StoreSaleRule { Product = id, From = dates.From, Until = dates.Until, DiscountPercent = dates.DiscountPercent });
        changed();
        RebuildGrid();
        RebuildPreview();
    }

    private void EditSelected()
    {
        List<StoreSaleRule> sales = SelectedSales();
        if (sales.Count == 0) return;
        List<string> names = sales.Select(s => data.FindStoreProduct(s.Product)?.Name ?? s.Product).ToList();
        using var dates = new StoreSaleForm(names, rules.SalesDiscountPercent, sales[0]);
        if (dates.ShowDialog(FindForm()) != DialogResult.OK) return;
        foreach (StoreSaleRule sale in sales)
        {
            sale.From = dates.From;
            sale.Until = dates.Until;
            sale.DiscountPercent = dates.DiscountPercent;
        }
        changed();
        RebuildGrid();
        RebuildPreview();
    }

    private void RemoveSelected()
    {
        List<StoreSaleRule> sales = SelectedSales();
        if (sales.Count == 0) return;
        foreach (StoreSaleRule sale in sales) rules.Sales.Remove(sale);
        changed();
        RebuildGrid();
        RebuildPreview();
    }

    private void RemoveEnded()
    {
        DateTime now = DateTime.Now;
        int removed = rules.Sales.RemoveAll(s => s.UntilTime.HasValue && s.UntilTime.Value <= now);
        if (removed == 0)
        {
            Ui.ShowInfo(FindForm(), L.T("No sale has ended."));
            return;
        }
        changed();
        RebuildGrid();
        RebuildPreview();
    }

    // ------------------------------------------------------------------ the preview

    private void RebuildPreview()
    {
        if (updating && previewCards.IsDisposed) return;
        previewCards.SuspendLayout();
        foreach (Control old in previewCards.Controls.Cast<Control>().ToList()) old.Dispose();
        previewCards.Controls.Clear();

        int mode = modeSwitch.SelectedIndex;
        var picks = new List<(GameConfig.StoreProduct Product, int Percent)>();
        string next = "";
        if (mode == SegRandom)
        {
            DateTime day = DateTime.Today.AddDays(Math.Max(0, dayBox.SelectedIndex));
            previewTitle.Text = L.F("The Sales shelf on {0}", day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            foreach (GameConfig.StoreProduct product in SaleDraw.Pick(ShownOnOtherShelves(), p => p.Id, p => p.Tags, day, rules.SalesRandomCount))
                picks.Add((product, rules.SalesDiscountPercent));
            next = L.T("The pick changes at midnight (the host's clock). Shown for an account that can buy everything: a product an account cannot buy any more, or has not the level for, is skipped for that account and the next one in the draw takes its place.");
        }
        else if (mode == SegSet)
        {
            previewTitle.Text = L.T("The Sales shelf now");
            DateTime now = DateTime.Now;
            DateTime? change = null;
            foreach (StoreSaleRule sale in rules.Sales)
            {
                DateTime? from = sale.FromTime, until = sale.UntilTime;
                if (until.HasValue && until.Value <= now) continue;
                if (from.HasValue && from.Value > now)
                {
                    change = change.HasValue && change.Value < from.Value ? change : from;
                    continue;
                }
                GameConfig.StoreProduct? product = data.FindStoreProduct(sale.Product);
                if (product == null || product.Disabled || (product.PreRelease && !rules.ShowPreRelease)) continue;
                if (rules.Products.TryGetValue(product.Id, out StoreProductRule? rule) && !rule.Enabled) continue;
                if (picks.Any(p => p.Product.Id == product.Id) || picks.Count >= 4) continue;
                picks.Add((product, sale.DiscountPercent ?? rules.SalesDiscountPercent));
                if (until.HasValue) change = change.HasValue && change.Value < until.Value ? change : until;
            }
            next = picks.Count == 0 && change == null ? L.T("Nothing is on sale now: add products and their dates above.")
                : change.HasValue ? L.F("The shelf changes next at {0} (the host's clock).", change.Value.ToString(StoreSaleRule.TimeFormat, CultureInfo.InvariantCulture))
                : L.T("These sales never end.");
        }
        foreach ((GameConfig.StoreProduct product, int percent) in picks)
        {
            int total = Math.Clamp(rules.DiscountFor(product.Id) + percent, 0, 100);
            var card = new StoreProductCard(product) { Discount = total, Note = "-" + total + "%", Interactive = false };
            previewCards.Controls.Add(card);
        }
        previewNote.Text = next;
        previewCards.ResumeLayout(true);
        FitPreview();
    }

    // The preview is as tall as its cards need (two rows of cards at most fit under the list of sales).
    private void FitPreview()
    {
        if (previewPanel.IsDisposed || !previewPanel.Visible) return;
        int width = Math.Max(300, previewPanel.ClientSize.Width);
        int cards = previewCards.Controls.Count == 0 ? 0 : previewCards.GetPreferredSize(new Size(width, 0)).Height;
        int height = previewTitle.Height + dayRow.Height * (dayRow.Visible ? 1 : 0) + cards + previewNote.GetPreferredSize(new Size(width, 0)).Height + 14;
        previewPanel.Height = previewPanel.Dock == DockStyle.Bottom ? Math.Min(height, Math.Max(170, Height / 2)) : height;
    }

    // What the other shelves of the General Store show: the products the daily draw takes from (the same rules as the server's
    // StoreShelves.Build, for an account that can buy everything).
    private List<GameConfig.StoreProduct> ShownOnOtherShelves()
    {
        var shown = new List<GameConfig.StoreProduct>();
        rules.Stores.TryGetValue(GeneralStore, out StoreShopRule? shop);
        if (shop != null && !shop.Enabled) return shown;
        foreach (GameConfig.StoreSection section in data.StoreSections.Where(s => s.StoreId == GeneralStore && !s.HasFiller))
        {
            StoreSectionRule? rule = null;
            shop?.Sections.TryGetValue(section.Id, out rule);
            if (rule != null && !rule.Enabled) continue;
            var chosen = new List<GameConfig.StoreProduct>();
            foreach (GameConfig.StoreProduct product in data.StoreProducts)
            {
                if (product.Disabled || product.Prices.Count == 0 || (product.PreRelease && !rules.ShowPreRelease)) continue;
                if (rules.Products.TryGetValue(product.Id, out StoreProductRule? productRule) && !productRule.Enabled) continue;
                bool match = product.Shelves.Contains(GeneralStore + "/" + section.Id);
                if (rule != null && ListMatches(rule.Include, product)) match = true;
                if (rule != null && ListMatches(rule.Exclude, product)) match = false;
                if (match) chosen.Add(product);
            }
            shown.AddRange(chosen.OrderBy(p => p.SortOrder).Take(section.Limit));
        }
        return shown;
    }

    private static bool ListMatches(List<string> entries, GameConfig.StoreProduct product)
    {
        foreach (string entry in entries)
        {
            if (entry.StartsWith("tag:", StringComparison.OrdinalIgnoreCase))
            {
                if (product.Tags.Contains(entry.Substring(4).Trim())) return true;
            }
            else if (entry.Trim() == product.Id) return true;
        }
        return false;
    }

    // The General tab changed the store's discount or price mode: the prices drawn change too.
    public void RefreshRules()
    {
        UpdateNote();
        RebuildGrid();
        RebuildPreview();
    }
}
