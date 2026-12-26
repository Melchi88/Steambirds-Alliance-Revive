using System.Globalization;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "Currency packages" tab of the Store page: the "Buy currency" window of the game's stores (stores.json "currencyPackagesEnabled" and
// "currencyPackages"; Server\Stores\CurrencyPackages.cs). The original sold gold for real money on Steam; that backend is gone, so
// this is a reconstruction and it is OFF by default. A package gives gold, iron or scrap at once, free or for another in-game currency.
internal sealed class CurrencyPackagesView : UserControl
{
    private static readonly (string Id, string Name)[] Currencies =
    {
        ("gold", "Gold"), ("iron", "Iron"), ("newscrap", "Scrap")
    };

    private readonly StoreRules rules;
    private readonly Action changed;
    private readonly ThemedCheckBox enabled;
    private readonly ListView list;
    private readonly Label problem;
    private readonly TableLayoutPanel form;
    private readonly ThemedTextBox id;
    private readonly ThemedComboBox currency;
    private readonly NumberBox amount;
    private readonly NumberBox price;
    private readonly ThemedTextBox label;
    private readonly ThemedComboBox payCurrency;
    private readonly NumberBox payAmount;
    private readonly NumberBox maxPerAccount;
    private readonly ThemedButton remove;
    private bool loading;

    public CurrencyPackagesView(StoreRules rules, ToolTip tip, Action changed)
    {
        this.rules = rules;
        this.changed = changed;

        enabled = new ThemedCheckBox { Text = L.T("Sell currency packages (the Buy currency window)"), AutoSize = true, Checked = rules.CurrencyPackagesEnabled, Margin = new Padding(3, 6, 3, 3) };
        enabled.CheckedChanged += (_, _) =>
        {
            if (loading) return;
            rules.CurrencyPackagesEnabled = enabled.Checked;
            ShowState();
            changed();
        };
        tip.SetToolTip(enabled, L.T("On (default): the window lists the packages below and picking one gives the currency at once. Off: the window opens empty, like the game without its payment service."));

        Label help = Ui.Wrapping(L.T("Reconstruction: the original sold gold for real money on Steam and that service is gone. Here a package gives the currency at once, for nothing or for another in-game currency; the \"$\" the window shows is only a label you write, nothing real is charged. Use it to gift currency, or to let players trade gold for iron."), 760, gray: true);
        help.Dock = DockStyle.Top;

        list = Ui.Grid((L.T("Package"), 140), (L.T("Gives"), 130), (L.T("Costs"), 130), (L.T("Window shows"), 110), (L.T("Limit per account"), 120));
        list.Dock = DockStyle.Fill;
        list.MultiSelect = false;
        list.SelectedIndexChanged += (_, _) => LoadSelected();

        ThemedButton add = Ui.Button(L.T("Add package"), (_, _) => AddPackage());
        remove = Ui.Button(L.T("Remove package"), (_, _) => RemovePackage());
        problem = Ui.Note("");
        var buttons = Ui.WrapFlow(add, remove, problem);
        buttons.Dock = DockStyle.Top;

        id = new ThemedTextBox { Width = 200, MaxLength = 40 };
        currency = CurrencyCombo(false);
        amount = Number(1, 100_000_000, 0);
        price = Number(0, 100000, 2);
        label = new ThemedTextBox { Width = 200, MaxLength = 40 };
        payCurrency = CurrencyCombo(true);
        payAmount = Number(0, 100_000_000, 0);
        maxPerAccount = Number(0, 1_000_000, 0);

        tip.SetToolTip(id, L.T("A unique name for the package (letters, digits and _). Players do not see it."));
        tip.SetToolTip(currency, L.T("The currency the account gets."));
        tip.SetToolTip(amount, L.T("How much of it the account gets (1 or more)."));
        tip.SetToolTip(price, L.T("The number the window shows after \"$\" (for example 4.99). Only a label: nothing is charged. 0 shows \"$ 0\"."));
        tip.SetToolTip(label, L.T("The ribbon text of the package in the window, for example Most Popular. May be empty."));
        tip.SetToolTip(payCurrency, L.T("An in-game currency the account pays for the package. \"Nothing\" = a free gift."));
        tip.SetToolTip(payAmount, L.T("How much of that currency the package costs (0 = free). Ignored when the currency above is Nothing."));
        tip.SetToolTip(maxPerAccount, L.T("How many times one account can take the package. 0 = no limit."));

        foreach (Control c in new Control[] { id, label })
            ((ThemedTextBox)c).TextChanged += (_, _) => Edited();
        foreach (ThemedComboBox c in new[] { currency, payCurrency }) c.SelectedIndexChanged += (_, _) => Edited();
        foreach (NumberBox n in new[] { amount, price, payAmount, maxPerAccount }) n.ValueChanged += (_, _) => Edited();

        form = Ui.Table(2);
        form.Dock = DockStyle.Top;
        Ui.AddRow(form, Ui.Text(L.T("Name:")), id);
        Ui.AddRow(form, Ui.Text(L.T("Gives:")), Inline(amount, currency));
        Ui.AddRow(form, Ui.Text(L.T("Price label shown ($):")), price);
        Ui.AddRow(form, Ui.Text(L.T("Ribbon text:")), label);
        Ui.AddRow(form, Ui.Text(L.T("Costs:")), Inline(payAmount, payCurrency));
        Ui.AddRow(form, Ui.Text(L.T("Limit per account (0 = none):")), maxPerAccount);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 150 };
        split.Panel1.Controls.Add(list);
        split.Panel1.Controls.Add(buttons);
        split.Panel2.Controls.Add(form);

        Controls.Add(split);
        Controls.Add(help);
        Controls.Add(enabled);
        enabled.Dock = DockStyle.Top;
        Fill(0);
    }

    private static NumberBox Number(int min, int max, int decimals) => new NumberBox
    {
        Minimum = min,
        Maximum = max,
        DecimalPlaces = decimals,
        Width = 120,
        TextAlign = HorizontalAlignment.Right,
        Margin = new Padding(3, 4, 3, 3)
    };

    private static FlowLayoutPanel Inline(Control a, Control b)
    {
        var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        panel.Controls.Add(a);
        panel.Controls.Add(b);
        return panel;
    }

    private static ThemedComboBox CurrencyCombo(bool allowNothing)
    {
        var combo = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130, Margin = new Padding(3, 4, 3, 3) };
        if (allowNothing) combo.Items.Add(L.T("Nothing (free)"));
        foreach ((string _, string name) in Currencies) combo.Items.Add(L.T(name));
        combo.SelectedIndex = 0;
        return combo;
    }

    private static string CurrencyName(string idText)
    {
        foreach ((string cid, string name) in Currencies) if (cid == idText) return L.T(name);
        return idText;
    }

    private CurrencyPackageRule? Selected()
    {
        if (list.SelectedItems.Count == 0) return null;
        return list.SelectedItems[0].Tag as CurrencyPackageRule;
    }

    // Rebuilds the list and selects the row with the index (or none).
    private void Fill(int select)
    {
        loading = true;
        list.BeginUpdate();
        list.Items.Clear();
        foreach (CurrencyPackageRule p in rules.CurrencyPackages)
        {
            var item = new ListViewItem(p.Id) { Tag = p };
            item.SubItems.Add(p.Amount.ToString("N0", CultureInfo.CurrentCulture) + " " + CurrencyName(p.Currency));
            item.SubItems.Add(p.PayAmount > 0 && p.PayCurrency.Length > 0 ? p.PayAmount.ToString("N0", CultureInfo.CurrentCulture) + " " + CurrencyName(p.PayCurrency) : L.T("Free"));
            item.SubItems.Add("$ " + p.Price.ToString("0.##", CultureInfo.CurrentCulture));
            item.SubItems.Add(p.MaxPerAccount > 0 ? p.MaxPerAccount.ToString(CultureInfo.CurrentCulture) : L.T("No limit"));
            list.Items.Add(item);
        }
        if (list.Items.Count > 0) list.Items[Math.Clamp(select, 0, list.Items.Count - 1)].Selected = true;
        list.EndUpdate();
        loading = false;
        LoadSelected();
        ShowState();
    }

    // The fields show the selected package; with none selected they are disabled and the empty state says what to do.
    private void LoadSelected()
    {
        if (loading) return;
        CurrencyPackageRule? p = Selected();
        loading = true;
        form.Enabled = p != null;
        remove.Enabled = p != null;
        if (p != null)
        {
            id.Text = p.Id;
            currency.SelectedIndex = Math.Max(0, Array.FindIndex(Currencies, c => c.Id == p.Currency));
            amount.Value = Math.Clamp(p.Amount, (int)amount.Minimum, (int)amount.Maximum);
            price.Value = Math.Clamp((decimal)p.Price, price.Minimum, price.Maximum);
            label.Text = p.Label;
            payCurrency.SelectedIndex = p.PayCurrency.Length == 0 ? 0 : 1 + Math.Max(0, Array.FindIndex(Currencies, c => c.Id == p.PayCurrency));
            payAmount.Value = Math.Clamp(p.PayAmount, 0, (int)payAmount.Maximum);
            maxPerAccount.Value = Math.Clamp(p.MaxPerAccount, 0, (int)maxPerAccount.Maximum);
            payAmount.Enabled = payCurrency.SelectedIndex > 0;
        }
        loading = false;
        ShowState();
    }

    private void Edited()
    {
        if (loading) return;
        CurrencyPackageRule? p = Selected();
        if (p == null) return;
        p.Id = id.Text.Trim();
        p.Currency = Currencies[Math.Max(0, currency.SelectedIndex)].Id;
        p.Amount = (int)amount.Value;
        p.Price = (double)price.Value;
        p.Label = label.Text.Trim();
        p.PayCurrency = payCurrency.SelectedIndex <= 0 ? "" : Currencies[payCurrency.SelectedIndex - 1].Id;
        p.PayAmount = p.PayCurrency.Length == 0 ? 0 : (int)payAmount.Value;
        payAmount.Enabled = payCurrency.SelectedIndex > 0;
        ListViewItem row = list.SelectedItems[0];
        row.Text = p.Id;
        row.SubItems[1].Text = p.Amount.ToString("N0", CultureInfo.CurrentCulture) + " " + CurrencyName(p.Currency);
        row.SubItems[2].Text = p.PayAmount > 0 && p.PayCurrency.Length > 0 ? p.PayAmount.ToString("N0", CultureInfo.CurrentCulture) + " " + CurrencyName(p.PayCurrency) : L.T("Free");
        row.SubItems[3].Text = "$ " + p.Price.ToString("0.##", CultureInfo.CurrentCulture);
        p.MaxPerAccount = (int)maxPerAccount.Value;
        row.SubItems[4].Text = p.MaxPerAccount > 0 ? p.MaxPerAccount.ToString(CultureInfo.CurrentCulture) : L.T("No limit");
        ShowState();
        changed();
    }

    private void AddPackage()
    {
        int n = rules.CurrencyPackages.Count + 1;
        string name;
        do name = "package_" + n++; while (rules.CurrencyPackages.Any(p => p.Id == name));
        rules.CurrencyPackages.Add(new CurrencyPackageRule { Id = name, Amount = 1000 });
        Fill(rules.CurrencyPackages.Count - 1);
        changed();
    }

    private void RemovePackage()
    {
        CurrencyPackageRule? p = Selected();
        if (p == null) return;
        int at = list.SelectedIndices[0];
        rules.CurrencyPackages.Remove(p);
        Fill(at);
        changed();
    }

    // The message under the list: what is wrong (the server leaves such a package out) or what to do.
    private void ShowState()
    {
        if (loading) return;
        string? bad = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (CurrencyPackageRule p in rules.CurrencyPackages)
        {
            if (p.Id.Length == 0) { bad = L.T("A package has no name: the server leaves it out."); break; }
            if (!seen.Add(p.Id)) { bad = L.F("Two packages are named \"{0}\": the server only lists the first.", p.Id); break; }
            if (p.Amount <= 0) { bad = L.F("The package \"{0}\" gives nothing: the server leaves it out.", p.Id); break; }
        }
        if (bad != null) Ui.SetStatus(problem, bad, TextRole.Bad);
        else if (rules.CurrencyPackages.Count == 0) Ui.SetStatus(problem, L.T("No packages yet: use Add package. The window stays empty until there is one."), TextRole.Muted);
        else if (!rules.CurrencyPackagesEnabled) Ui.SetStatus(problem, L.T("Packages are off: turn on the switch above to show them in the game."), TextRole.Warn);
        else Ui.SetStatus(problem, L.F("{0} package(s) in the Buy currency window.", rules.CurrencyPackages.Count), TextRole.Good);
    }
}
