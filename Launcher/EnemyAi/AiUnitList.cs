using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The unit picker shared by the Enemy AI tab (docked on the left), the pop-up window of the other editors and the enemy list of the
// open world: an AssetBrowser over UnitCatalog. Folders come from AiUnitOrigins: Dungeons > each dungeon, World > each biome, Generic,
// All game units. A unit that lives in several places is listed in each. A unit with no AI file is drawn in a different color; on the
// Enemy AI tab a unit that already has its own AI (not a generic one) is drawn green.
// The tiles go from big pictures down to a plain list (Ctrl + wheel, + and -); docked, the list starts as a list.
internal sealed class AiUnitList : UserControl
{
    private readonly bool compact;
    private readonly string hint;
    private readonly string key;
    private AssetBrowser? browser;
    private UnitCatalog? catalog;
    private AiUnitChoice? currentChoice;
    private string filterText = "";

    // "compact": the folders are a drop-down over the tiles (a narrow tab) instead of a tree on the left.
    public AiUnitList(string hint, bool compact = true, string key = "units-docked")
    {
        this.hint = hint;
        this.compact = compact;
        this.key = key;
        Dock = DockStyle.Fill;
    }

    // A unit was clicked (or Enter was pressed on the only unit the filter leaves).
    public event Action<AiUnitChoice>? Chosen;

    // The unit selected now (null when none is).
    public AiUnitChoice? Current => currentChoice;

    public void FocusFilter() => browser?.FocusFilter();

    // The folders the unit is listed under ("World", "Imperial Palace"), for the context bar.
    public string[] PathOf(AiUnitChoice? unit) => catalog?.PathOfUnit(unit) ?? Array.Empty<string>();

    // Rebuilds the list from these groups. The unit with this label stays selected, and choosing it does not raise Chosen.
    // personal, when given, paints those units green: they already have an AI of their own (not a generic one).
    public void Set(List<AiUnitGroup> groups, Func<AiUnitChoice, bool> hasAi, string currentLabel, Func<AiUnitChoice, bool>? personal = null)
    {
        if (browser != null)
        {
            filterText = browser.FilterText;
            Controls.Remove(browser);
            browser.Dispose();
        }
        catalog = new UnitCatalog(groups, hasAi, personal, key, compact ? 0 : 96);
        browser = new AssetBrowser(catalog.Catalog, false, compact) { Hint = hint };
        AiUnitChoice? wanted = currentLabel.Length == 0 ? null : groups.SelectMany(g => g.AllUnits()).FirstOrDefault(u => u.Label == currentLabel);
        currentChoice = wanted;
        UnitCatalog built = catalog;
        browser.Chosen += id =>
        {
            AiUnitChoice? unit = built.ChoiceOf(id);
            if (unit == null) return;
            currentChoice = unit;
            browser?.SetSelected(new[] { id });
            Chosen?.Invoke(unit);
        };
        browser.Fill(catalog.Names, wanted == null ? Array.Empty<string>() : new[] { catalog.IdOf(wanted) }, false);
        Controls.Add(browser);
        if (filterText.Length > 0) browser.SetFilterText(filterText);
    }

    // Shows this unit in the list without raising Chosen.
    public void ShowSelection(AiUnitChoice? unit)
    {
        currentChoice = unit;
        if (browser == null || catalog == null) return;
        string id = catalog.IdOf(unit);
        browser.SetSelected(id.Length == 0 ? Array.Empty<string>() : new[] { id });
        if (id.Length > 0) browser.EnsureVisible(id);
    }
}
