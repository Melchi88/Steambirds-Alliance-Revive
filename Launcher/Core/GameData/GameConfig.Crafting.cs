namespace SteambirdsLauncher.Core.GameData;

// The Workshop recipes of the game, from "Quests/quests_crafting" of the configBinary (the same file the server reads in
// Server\Crafting\CraftingRecipes.cs): each recipe is a quest whose goals are what the player hands in. What a recipe MAKES is not in the
// game's data (it lived on the original server), so the launcher takes it from crafting.json and the recipe name, as the server does.
// The Crafting page of the Server tab lists them.
public sealed partial class GameConfig
{
    // One thing a recipe takes: items (any of the listed ids), an ingredient of the wallet or a currency.
    public sealed class CraftGoal
    {
        public string Type { get; init; } = "";
        public int Target { get; init; } = 1;
        public List<string> Items { get; } = new List<string>();
        public string Ingredient { get; init; } = "";
        public string Currency { get; init; } = "";

        // The goal can be paid in parts (the 16 nanite recipes).
        public bool Partial { get; init; }
    }

    public sealed class CraftRecipe
    {
        public string Id { get; init; } = "";
        public string Title { get; init; } = "";
        public string CategoryId { get; init; } = "";
        public string Category { get; init; } = "";
        public float SortPriority { get; init; }
        public List<CraftGoal> Goals { get; } = new List<CraftGoal>();
    }

    public List<CraftRecipe> CraftRecipes { get; } = new List<CraftRecipe>();

    // Display names of the items and the ingredients (Texts/en-US/item and Texts/en-US/ingredient), for the costs the page shows.
    public Dictionary<string, string> ItemDisplayNames { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
    public Dictionary<string, string> IngredientDisplayNames { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    public bool HasCrafting => CraftRecipes.Count > 0;

    private void ReadCrafting(Dictionary<string, ConfigNode> files)
    {
        ConfigNode Get(string name) => files.TryGetValue(name, out ConfigNode? node) ? node : ConfigNode.Missing;
        foreach (KeyValuePair<string, ConfigNode> item in Get("Texts/en-US/item").Pairs)
        {
            string name = item.Value["name"].AsString("");
            if (name.Length > 0) ItemDisplayNames[item.Key] = name;
        }
        foreach (KeyValuePair<string, ConfigNode> ingredient in Get("Texts/en-US/ingredient").Pairs)
        {
            string name = ingredient.Value["name"].AsString("");
            if (name.Length > 0) IngredientDisplayNames[ingredient.Key] = name;
        }

        ConfigNode file = Get("Quests/quests_crafting");
        if (file.IsMissing) return;
        ConfigNode titles = Get("Texts/en-US/quests");
        ConfigNode ui = Get("Texts/en-US/ui");

        // Templates (crafting_template) give the fields a recipe does not write itself (DarkConfig "inherit").
        var byId = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);
        foreach (ConfigNode n in file.Items)
        {
            string id = n["id"].AsString("");
            if (id.Length > 0) byId[id] = n;
        }

        string Field(ConfigNode n, string key, int depth = 0)
        {
            string own = n[key].AsString("");
            if (own.Length > 0 || depth > 8) return own;
            foreach (string parent in n["inherit"].AsStringList())
            {
                if (!byId.TryGetValue(parent, out ConfigNode? p)) continue;
                string inherited = Field(p, key, depth + 1);
                if (inherited.Length > 0) return inherited;
            }
            return "";
        }

        foreach (ConfigNode n in file.Items)
        {
            string id = n["id"].AsString("");
            if (id.Length == 0 || n["template"].AsBool(false) || n["obsolete"].AsBool(false)) continue;

            string categoryId = Field(n, "rewardCategory");
            string category = categoryId.Length > 0 ? ui[categoryId].AsString("") : "";
            var recipe = new CraftRecipe
            {
                Id = id,
                Title = titles[id]["title"].AsString(id),
                CategoryId = categoryId,
                Category = category.Length > 0 ? category : categoryId.Length > 0 ? categoryId : "",
                SortPriority = n["listSortPriority"].AsFloat(0f)
            };
            foreach (ConfigNode g in n["goals"].Items)
            {
                var goal = new CraftGoal
                {
                    Type = g["type"].AsString("").ToLowerInvariant(),
                    Target = Math.Max(1, g["target"].AsInt(1)),
                    Ingredient = g["ingredient"].AsString(""),
                    Currency = g["currency"].AsString(""),
                    Partial = g["partialCompletionAllowed"].AsBool(false)
                };
                foreach (ConfigNode item in g["items"].Items)
                {
                    string itemId = item["id"].AsString("");
                    if (itemId.Length > 0) goal.Items.Add(itemId);
                }
                recipe.Goals.Add(goal);
            }
            if (recipe.Goals.Count > 0) CraftRecipes.Add(recipe);
        }
        CraftRecipes.Sort((a, b) =>
        {
            int c = string.Compare(a.Category, b.Category, StringComparison.CurrentCultureIgnoreCase);
            if (c != 0) return c;
            c = a.SortPriority.CompareTo(b.SortPriority);
            return c != 0 ? c : string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
        });
    }
}
