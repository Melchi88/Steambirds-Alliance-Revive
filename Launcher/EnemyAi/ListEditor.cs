using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// A list of JSON objects of an array (the states of a brain, the transitions of a state, the conditions of a transition, summon
// lines) with the shared list toolbar: Add, Duplicate, Up, Down and Delete. The text of each line comes from "describe". The keys
// work while the list has the focus: Insert adds, Delete deletes, Ctrl+D duplicates, Alt+Up / Alt+Down move.
internal sealed class ListEditor : Panel
{
    private readonly ListBox list;
    private readonly ListToolbar toolbar;
    private readonly Func<JsonObject> newItem;
    private readonly Func<JsonObject, string> describe;
    private readonly Func<JsonObject, JsonObject>? copyItem;
    private JsonArray? array;
    private Func<JsonArray>? create;
    private bool loading;
    private bool readOnly;

    // "copyItem" makes the copy Duplicate inserts (the states list gives the copy a new name); null = an exact copy.
    public ListEditor(Func<JsonObject> newItem, Func<JsonObject, string> describe, int height, bool canDuplicate = true, Func<JsonObject, JsonObject>? copyItem = null,
        string addText = "Add")
    {
        this.newItem = newItem;
        this.describe = describe;
        this.copyItem = copyItem;
        Height = LogicalToDeviceUnits(height);
        Dock = DockStyle.Fill;
        Margin = new Padding(0, 0, 0, 4);

        list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, BorderStyle = BorderStyle.FixedSingle };
        list.SelectedIndexChanged += (_, _) =>
        {
            if (!loading) SelectionChanged?.Invoke(Current);
            UpdateButtons();
        };
        list.KeyDown += OnListKey;
        // A right-click picks the row under the mouse first, so its menu acts on that row.
        list.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            int index = list.IndexFromPoint(e.Location);
            if (index >= 0 && index != list.SelectedIndex) list.SelectedIndex = index;
            list.Focus();
        };

        toolbar = new ListToolbar(addText) { Dock = DockStyle.Top };
        toolbar.ShowDuplicate = canDuplicate;
        toolbar.AddButton.Click += (_, _) => AddItem();
        toolbar.DuplicateButton.Click += (_, _) => DuplicateItem();
        toolbar.UpButton.Click += (_, _) => MoveItem(-1);
        toolbar.DownButton.Click += (_, _) => MoveItem(1);
        toolbar.DeleteButton.Click += (_, _) => DeleteItem();

        Controls.Add(list);
        Controls.Add(toolbar);
        UpdateButtons();
    }

    // Something was added, removed, moved or its text changed.
    public event Action? Edited;
    public event Action<JsonObject?>? SelectionChanged;

    // Replaces Add (the summon lines turn the state's single line into a list first). Returns the array the item went to, or null.
    public Func<JsonObject, JsonArray?>? AddHandler { get; set; }

    public JsonObject? Current => list.SelectedIndex >= 0 && array != null && list.SelectedIndex < array.Count ? array[list.SelectedIndex] as JsonObject : null;
    public int Count => array?.Count ?? 0;
    public int SelectedIndex => list.SelectedIndex;
    public ListToolbar Toolbar => toolbar;
    public ListBox List => list;
    public bool ListFocused => list.Focused;

    // A list that only shows (a file that cannot be changed here): the toolbar is off.
    public bool ReadOnly
    {
        get => readOnly;
        set
        {
            readOnly = value;
            UpdateButtons();
        }
    }

    // Columns of the rows, in dialog units (a row separates its columns with tabs).
    public void SetTabStops(params int[] dialogUnits)
    {
        list.UseTabStops = true;
        list.UseCustomTabOffsets = true;
        list.CustomTabOffsets.Clear();
        foreach (int stop in dialogUnits) list.CustomTabOffsets.Add(stop);
        RefreshText();
    }

    // "create" makes the array in its parent when the first item is added (the array may not exist in the file yet).
    public void Bind(JsonArray? items, Func<JsonArray>? create, int select = -1)
    {
        array = items;
        this.create = create;
        Fill(select);
        SelectionChanged?.Invoke(Current);
    }

    public void Unbind() => Bind(null, null);

    // Selects the item whose "id" is this (the states list, when a node of the graph is clicked).
    public void SelectById(string id)
    {
        if (array == null) return;
        int at = 0;
        foreach (JsonObject item in Json.Objects(array))
        {
            if (Json.Str(item, "id") == id)
            {
                if (list.SelectedIndex != at) list.SelectedIndex = at;
                return;
            }
            at++;
        }
    }

    public void SelectIndex(int index)
    {
        if (index >= 0 && index < list.Items.Count && list.SelectedIndex != index) list.SelectedIndex = index;
    }

    // The text of the lines again (a value changed).
    public void RefreshText()
    {
        int at = list.SelectedIndex;
        Fill(at);
    }

    public void FocusList() => list.Focus();

    private void Fill(int select)
    {
        loading = true;
        try
        {
            list.BeginUpdate();
            list.Items.Clear();
            if (array != null)
            {
                foreach (JsonObject item in Json.Objects(array)) list.Items.Add(describe(item));
            }
            if (list.Items.Count > 0) list.SelectedIndex = Math.Clamp(select < 0 ? 0 : select, 0, list.Items.Count - 1);
            list.EndUpdate();
        }
        finally
        {
            loading = false;
        }
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool bound = (array != null || create != null || AddHandler != null) && !readOnly;
        bool any = Current != null && !readOnly;
        toolbar.AddButton.Enabled = bound;
        toolbar.DuplicateButton.Enabled = any;
        toolbar.DeleteButton.Enabled = any;
        toolbar.UpButton.Enabled = any && list.SelectedIndex > 0;
        toolbar.DownButton.Enabled = any && list.SelectedIndex < list.Items.Count - 1;
    }

    private void OnListKey(object? sender, KeyEventArgs e)
    {
        if (readOnly) return;
        switch (e.KeyData)
        {
            case Keys.Insert:
                AddItem();
                break;
            case Keys.Delete:
                DeleteItem();
                break;
            case Keys.Control | Keys.D:
                if (toolbar.ShowDuplicate) DuplicateItem();
                break;
            case Keys.Alt | Keys.Up:
                MoveItem(-1);
                break;
            case Keys.Alt | Keys.Down:
                MoveItem(1);
                break;
            default:
                return;
        }
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private JsonArray Ensure()
    {
        if (array == null && create != null) array = create();
        return array ?? new JsonArray();
    }

    public void AddItem()
    {
        if (readOnly || (array == null && create == null && AddHandler == null)) return;
        JsonObject item = newItem();
        JsonArray target;
        if (AddHandler != null)
        {
            JsonArray? added = AddHandler(item);
            if (added == null) return;
            array = added;
            target = added;
        }
        else
        {
            target = Ensure();
            target.Add(item);
        }
        Fill(target.Count - 1);
        SelectionChanged?.Invoke(Current);
        Edited?.Invoke();
    }

    public void DuplicateItem()
    {
        if (readOnly || array == null || Current == null) return;
        int at = list.SelectedIndex;
        array.Insert(at + 1, copyItem != null ? copyItem(Current) : Current.DeepClone());
        Fill(at + 1);
        SelectionChanged?.Invoke(Current);
        Edited?.Invoke();
    }

    public void DeleteItem()
    {
        if (readOnly || array == null || Current == null) return;
        int at = list.SelectedIndex;
        array.RemoveAt(at);
        Fill(Math.Min(at, array.Count - 1));
        SelectionChanged?.Invoke(Current);
        Edited?.Invoke();
    }

    public void MoveItem(int delta)
    {
        if (readOnly || array == null || Current == null) return;
        int at = list.SelectedIndex;
        int to = at + delta;
        if (to < 0 || to >= array.Count) return;
        JsonNode? node = array[at];
        array.RemoveAt(at);
        array.Insert(to, node);
        Fill(to);
        Edited?.Invoke();
    }
}
