using System.Text.Json;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "New account defaults" page of the Server tab: the starting state of an account, the first time a player (Steam account)
// joins this server. Keys of progression.json and items.json the server already uses: the pilot rank, the unlocks
// (plane classes as pills), the starting money (a currency editor of its own) and the ingredients and storage items.
// One page, one Save button: the money is a custom editor of the page like the unlocks.
internal sealed class NewAccountsPage : UserControl
{
    private readonly LauncherContext context;
    private readonly SettingsPage defaults;

    public NewAccountsPage(LauncherContext context)
    {
        this.context = context;

        var pilotSection = new SettingsSection(L.T("Pilot"), "progression.json", SettingsSection.Only("startingPilotLevel", "startingUnlocks"));
        pilotSection.CustomEditors["startingUnlocks"] = UnlockEditor;
        var moneySection = new SettingsSection(L.T("Starting money"), "items.json", SettingsSection.Only("startingCurrencies"));
        moneySection.CustomEditors["startingCurrencies"] = MoneyEditor;
        var itemsSection = new SettingsSection(L.T("Ingredients and items"), "items.json",
            SettingsSection.Only("startingIngredients", "startingStorageItems"));
        defaults = new SettingsPage(context.ToolTip,
            L.T("Used for new accounts: the first time a player (Steam account) joins this server. Accounts that already exist are not changed (edit those in the Accounts page). The other progression and item settings are in the Progression and Items and loot pages."),
            pilotSection, moneySection, itemsSection)
        {
            Dock = DockStyle.Fill
        };

        Controls.Add(defaults);

        context.GameDataChanged += OnGameDataChanged;
    }

    private SettingEditor? UnlockEditor(SettingsSection section, JsoncProperty property)
    {
        List<string>? values = ReadStringArray(property.RawValue);
        if (values == null) return null;
        var checklist = new UnlockChecklist(context.GameData) { Dock = DockStyle.Fill };
        checklist.SetValue(values);
        List<string> baseline = checklist.GetValue();
        SettingEditor editor = SettingEditor.Custom(section, property, checklist,
            () => ToJsonArray(checklist.GetValue()),
            () => !SameItems(checklist.GetValue(), baseline));
        checklist.Changed += editor.NotifyChanged;
        return editor;
    }

    // Starting money (items.json "startingCurrencies"): one amount per currency of the game. Gold and iron are what the stores charge.
    private SettingEditor? MoneyEditor(SettingsSection section, JsoncProperty property)
    {
        Dictionary<string, int>? values = ReadAmounts(property.RawValue);
        if (values == null) return null;
        var fields = new CurrencyFields(context.GameData.Currencies) { Dock = DockStyle.Top };
        fields.SetValue(values);
        Dictionary<string, int> baseline = fields.GetValue();
        SettingEditor editor = SettingEditor.Custom(section, property, fields,
            () => CurrencyFields.ToJson(fields.GetValue()),
            () => !SameAmounts(fields.GetValue(), baseline));
        fields.Changed += editor.NotifyChanged;
        return editor;
    }

    private void OnGameDataChanged()
    {
        // The lists of classes and currencies come from the game: rebuild the editors (unless there are edits).
        if (!defaults.HasUnsavedChanges) defaults.Reload();
    }

    private static List<string>? ReadStringArray(string raw)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(raw, JsoncFile.ParseOptions);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return null;
            var result = new List<string>();
            foreach (JsonElement item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString())) result.Add(item.GetString()!);
            }
            return result;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Dictionary<string, int>? ReadAmounts(string raw)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(raw, JsoncFile.ParseOptions);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.Number) continue;
                result[property.Name] = property.Value.TryGetInt32(out int amount) ? amount : (int)Math.Round(property.Value.GetDouble());
            }
            return result;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool SameAmounts(Dictionary<string, int> a, Dictionary<string, int> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out int v) && v == p.Value);

    private static string ToJsonArray(List<string> values) =>
        values.Count == 0 ? "[]" : "[ " + string.Join(", ", values.Select(JsoncFile.FormatString)) + " ]";

    private static bool SameItems(List<string> a, List<string> b) =>
        a.Count == b.Count && a.All(x => b.Contains(x, StringComparer.OrdinalIgnoreCase));

    protected override void Dispose(bool disposing)
    {
        if (disposing) context.GameDataChanged -= OnGameDataChanged;
        base.Dispose(disposing);
    }
}
