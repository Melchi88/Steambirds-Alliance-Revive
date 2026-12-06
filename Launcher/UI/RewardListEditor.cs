using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// A short list of ids that a redeem code gives: currencies and ingredients (an id and an amount) or items (an id only). The box
// completes the ids the game knows and says what the typed id is; an id the game does not list can still be typed (a mod, a new item).
internal sealed class RewardListEditor : UserControl
{
    private readonly bool withAmount;
    private readonly IReadOnlyDictionary<string, string> known;
    private readonly ThemedListView list;
    private readonly ThemedTextBox idBox;
    private readonly NumberBox amountBox;
    private readonly Label nameLabel;
    private readonly ThemedButton addButton;
    private readonly ThemedButton removeButton;
    private readonly List<(string Id, int Amount)> rows = new List<(string Id, int Amount)>();
    private bool loading;

    public event Action? Changed;

    // known: the ids the game has, with a name when there is one. withAmount: false for items.
    public RewardListEditor(IReadOnlyDictionary<string, string> known, bool withAmount, ToolTip tip, string idHint)
    {
        this.known = known;
        this.withAmount = withAmount;
        bool names = known.Values.Any(v => v.Length > 0);

        list = withAmount
            ? Ui.Grid((L.T("Id"), 190), (L.T("Name"), names ? 170 : 0), (L.T("Amount"), 100))
            : Ui.Grid((L.T("Id"), 190), (L.T("Name"), 240));
        list.Dock = DockStyle.Fill;
        list.RowHeight = 22;
        list.SelectedIndexChanged += (_, _) => OnPick();

        idBox = new ThemedTextBox { Width = 190, Margin = new Padding(3, 4, 3, 3), PlaceholderText = idHint };
        if (known.Count > 0)
        {
            var source = new AutoCompleteStringCollection();
            source.AddRange(known.Keys.ToArray());
            idBox.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            idBox.AutoCompleteSource = AutoCompleteSource.CustomSource;
            idBox.AutoCompleteCustomSource = source;
        }
        idBox.TextChanged += (_, _) => ShowName();
        idBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            AddOrUpdate();
        };

        amountBox = new NumberBox
        {
            Minimum = 1,
            Maximum = 1_000_000_000,
            Value = 1,
            Width = 110,
            ThousandsSeparator = true,
            TextAlign = HorizontalAlignment.Right,
            Margin = new Padding(3, 4, 3, 3),
            Visible = withAmount
        };
        addButton = Ui.Button(withAmount ? L.T("Add or change") : L.T("Add"), (_, _) => AddOrUpdate());
        removeButton = Ui.Button(L.T("Remove"), (_, _) => RemoveSelected());
        removeButton.Enabled = false;
        tip.SetToolTip(idBox, withAmount ? L.T("Type an id (the box completes the ids the game has) and an amount, then Add or change.") : L.T("Type an item id (the box completes the ids of the item catalog) and press Add. Add an id twice to give two."));
        tip.SetToolTip(removeButton, L.T("Takes the selected row out of the list."));

        nameLabel = Ui.Note("");
        nameLabel.Margin = new Padding(3, 0, 3, 0);

        var inputs = Ui.Flow(idBox, amountBox, addButton, removeButton);
        inputs.Dock = DockStyle.Bottom;
        nameLabel.Dock = DockStyle.Bottom;

        Controls.Add(Ui.Framed(list));
        Controls.Add(nameLabel);
        Controls.Add(inputs);
        Size = new Size(580, 160);
        MinimumSize = new Size(480, 130);
    }

    // ------------------------------------------------------------------ values

    public void SetAmounts(Dictionary<string, int> values)
    {
        rows.Clear();
        foreach (KeyValuePair<string, int> pair in values) rows.Add((pair.Key, pair.Value));
        Rebuild(-1);
    }

    public Dictionary<string, int> GetAmounts()
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach ((string id, int amount) in rows) result[id] = amount;
        return result;
    }

    public void SetIds(IEnumerable<string> values)
    {
        rows.Clear();
        foreach (string id in values) rows.Add((id, 1));
        Rebuild(-1);
    }

    public List<string> GetIds() => rows.Select(r => r.Id).ToList();

    // ------------------------------------------------------------------ editing

    private void AddOrUpdate()
    {
        string id = idBox.Text.Trim();
        if (id.Length == 0) return;
        int amount = withAmount ? (int)amountBox.Value : 1;
        int at = withAmount ? rows.FindIndex(r => string.Equals(r.Id, id, StringComparison.Ordinal)) : -1;
        if (at >= 0) rows[at] = (id, amount);
        else
        {
            rows.Add((id, amount));
            at = rows.Count - 1;
        }
        Rebuild(at);
        idBox.Clear();
        idBox.Focus();
        Changed?.Invoke();
    }

    private void RemoveSelected()
    {
        if (list.SelectedIndices.Count == 0) return;
        int at = list.SelectedIndices[0];
        if (at < 0 || at >= rows.Count) return;
        rows.RemoveAt(at);
        Rebuild(Math.Min(at, rows.Count - 1));
        Changed?.Invoke();
    }

    private void OnPick()
    {
        removeButton.Enabled = list.SelectedIndices.Count > 0;
        if (loading || list.SelectedIndices.Count == 0) return;
        int at = list.SelectedIndices[0];
        if (at < 0 || at >= rows.Count) return;
        idBox.Text = rows[at].Id;
        if (withAmount) amountBox.Value = Math.Clamp(rows[at].Amount, (int)amountBox.Minimum, (int)amountBox.Maximum);
    }

    private void ShowName()
    {
        string id = idBox.Text.Trim();
        if (id.Length == 0 || known.Count == 0)
        {
            Ui.SetStatus(nameLabel, "", TextRole.Muted);
            return;
        }
        if (known.TryGetValue(id, out string? name)) Ui.SetStatus(nameLabel, name.Length > 0 ? name : L.T("Known id."), TextRole.Good);
        else Ui.SetStatus(nameLabel, L.T("The game does not list this id (it still works if the server knows it)."), TextRole.Warn);
    }

    private void Rebuild(int select)
    {
        loading = true;
        try
        {
            list.BeginUpdate();
            list.Items.Clear();
            foreach ((string id, int amount) in rows)
            {
                var item = new ListViewItem(id);
                item.SubItems.Add(known.TryGetValue(id, out string? name) ? name : "");
                if (withAmount) item.SubItems.Add(amount.ToString("N0"));
                list.Items.Add(item);
            }
            list.EndUpdate();
            if (select >= 0 && select < list.Items.Count) list.Items[select].Selected = true;
            removeButton.Enabled = list.SelectedIndices.Count > 0;
        }
        finally
        {
            loading = false;
        }
    }
}
