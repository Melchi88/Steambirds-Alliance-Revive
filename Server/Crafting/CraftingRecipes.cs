// Crafting recipes of the Workshop (quest giver "crafter"), read from the game's configBinary.
//
// In this game a recipe is a quest: Quests/quests_crafting holds every one (type crafting, permanent, completeAtGiver crafter,
// replay immediate, through the template "crafting_template"). Each recipe is a list of goals the player hands in:
//   collect     N items of an id (items[].id), from the cargo, the equipped slots or the storage
//   ingredient  N of an ingredient of the wallet (PlayerData.ingredientInventory)
//   currency    N of a currency (only the Orbitroid summon: 30000 newscrap)
// A goal with partialCompletionAllowed (the 16 nanite recipes) can be paid in parts; the client keeps what was paid in
// PlayerQuestData.goalProgress.
//
// What a recipe MAKES only existed on the original server: the client config has no reward. It is rebuilt here (a
// reconstruction, see docs\crafting.md): the recipe id names the item ("NEW_fusion_laser_8" -> "laser_8",
// "NEW_craft_trail_boss_avatar" -> "trail_boss_avatar", "craft_craft_nanite_damage" -> "craft_nanite_damage"), and the game's
// own texts agree ("Fusion: Flame Laser II"). A recipe that hands in an ingredient pickup item ("convert_copper" takes
// "ingredient_copper_x10_ingpickup") gives that ingredient. The few other recipes are in crafting.json ("outputs"), where
// the host can also change any of them.
public sealed class CraftGoal
{
    public string Type = "";              // collect, ingredient, currency
    public int Target;
    public List<string> Items = new List<string>();   // collect: item ids (any of them counts)
    public string Ingredient = "";
    public string Currency = "";
    public bool Partial;                  // partialCompletionAllowed

    public override string ToString()
    {
        switch (Type)
        {
            case "collect": return Target + "x " + string.Join("|", Items);
            case "ingredient": return Target + "x " + Ingredient;
            case "currency": return Target + " " + Currency;
        }
        return Target + "x " + Type;
    }
}

public sealed class CraftOutput
{
    // QuestRewardType name: Item, Ingredient or Currency.
    public string Type { get; set; } = "Item";
    public string Id { get; set; } = "";
    public int Amount { get; set; } = 1;

    public override string ToString() => (Amount != 1 ? Amount + "x " : "") + Id + (Type == "Item" ? "" : " (" + Type.ToLowerInvariant() + ")");
}

public sealed class CraftRecipe
{
    public string Id = "";
    public string Giver = "";             // completeAtGiver ("crafter")
    public string Category = "";          // laser, secondary, trail... (the client groups by rewardCategory)
    public float SortPriority;
    public List<CraftGoal> Goals = new List<CraftGoal>();
    public CraftOutput? Output;           // null: no output found (the recipe is left out of the Workshop)
    public string OutputSource = "";      // "name", "ingredient pickup" or "crafting.json"

    public bool IsPartial => Goals.Any(g => g.Partial);
}

public static class CraftingRecipes
{
    public const string ConfigFile = "Quests/quests_crafting";
    public const string WorkshopGiver = "crafter";

    private static readonly object gate = new object();
    private static Dictionary<string, CraftRecipe> recipes = new Dictionary<string, CraftRecipe>(StringComparer.Ordinal);
    private static DateTime builtFor = DateTime.MinValue;   // CraftingSettingsFile.ReadAt the list was built with
    private static Action<string, string> log = (_, _) => { };

    public static void Start(Action<string, string> log)
    {
        CraftingRecipes.log = log;
        Rebuild();
    }

    // Every recipe of the game that has an output (also the ones crafting.json turns off: see Enabled).
    public static IReadOnlyDictionary<string, CraftRecipe> All
    {
        get
        {
            lock (gate)
            {
                _ = CraftingSettingsFile.Current;      // rereads crafting.json when it changed
                if (CraftingSettingsFile.ReadAt != builtFor) Rebuild();
                return recipes;
            }
        }
    }

    public static CraftRecipe? Get(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        return All.TryGetValue(id, out CraftRecipe? r) ? r : null;
    }

    // Recipes the Workshop shows: with an output and not turned off in crafting.json.
    public static List<CraftRecipe> Enabled(string giver)
    {
        CraftingSettings settings = CraftingSettingsFile.Current;
        if (!settings.CraftingEnabled) return new List<CraftRecipe>();
        var off = new HashSet<string>(settings.DisabledRecipes, StringComparer.Ordinal);
        return All.Values.Where(r => r.Giver == giver && r.Output != null && !off.Contains(r.Id)).ToList();
    }

    public static bool IsEnabled(CraftRecipe recipe)
    {
        CraftingSettings settings = CraftingSettingsFile.Current;
        return settings.CraftingEnabled && recipe.Output != null && !settings.DisabledRecipes.Contains(recipe.Id, StringComparer.Ordinal);
    }

    private static void Rebuild()
    {
        lock (gate)
        {
            builtFor = CraftingSettingsFile.ReadAt;
            var result = new Dictionary<string, CraftRecipe>(StringComparer.Ordinal);
            ConfigNode file = ConfigBinary.Get(ConfigFile);
            if (file.IsMissing)
            {
                recipes = result;
                log("CRAFT", "no '" + ConfigFile + "' in the configBinary: the Workshop has no recipes");
                return;
            }

            // Templates (crafting_template) give the fields a recipe does not write itself.
            var byId = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);
            foreach (ConfigNode n in file.Items)
            {
                string id = n["id"].AsString("");
                if (id.Length > 0) byId[id] = n;
            }

            CraftingSettings settings = CraftingSettingsFile.Current;
            int obsolete = 0, noOutput = 0, unknownGoal = 0;
            var missing = new List<string>();
            foreach (ConfigNode n in file.Items)
            {
                string id = n["id"].AsString("");
                if (id.Length == 0 || n["template"].AsBool(false)) continue;
                if (n["obsolete"].AsBool(false)) { obsolete++; continue; }

                var recipe = new CraftRecipe
                {
                    Id = id,
                    Giver = Field(n, byId, "completeAtGiver"),
                    Category = Field(n, byId, "rewardCategory"),
                    SortPriority = n["listSortPriority"].AsFloat(0f)
                };
                if (recipe.Giver.Length == 0) recipe.Giver = WorkshopGiver;

                bool ok = true;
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
                    bool valid = goal.Type switch
                    {
                        "collect" => goal.Items.Count > 0,
                        "ingredient" => goal.Ingredient.Length > 0,
                        "currency" => goal.Currency.Length > 0,
                        _ => false
                    };
                    if (!valid) ok = false;
                    recipe.Goals.Add(goal);
                }
                if (!ok || recipe.Goals.Count == 0) { unknownGoal++; continue; }

                FindOutput(recipe, settings);
                if (recipe.Output == null) { noOutput++; missing.Add(id); }
                result[id] = recipe;
            }
            recipes = result;

            int withOutput = result.Values.Count(r => r.Output != null);
            log("CRAFT", result.Count + " crafting recipe(s) in the game (" + obsolete + " obsolete left out" +
                (unknownGoal > 0 ? ", " + unknownGoal + " with a goal the server does not know" : "") + "), " + withOutput +
                " with an output (" + result.Values.Count(r => r.OutputSource == "name") + " from the recipe name, " +
                result.Values.Count(r => r.OutputSource == "ingredient pickup") + " from an ingredient pickup, " +
                result.Values.Count(r => r.OutputSource == CraftingSettingsFile.FileName) + " from " + CraftingSettingsFile.FileName + ")" +
                (missing.Count > 0 ? "; no output for " + string.Join(", ", missing.Take(10)) + (missing.Count > 10 ? "..." : "") +
                 " (add them to \"outputs\" in " + CraftingSettingsFile.FileName + ")" : ""));
        }
    }

    // A field of the recipe, or of the templates it inherits from (DarkConfig "inherit").
    private static string Field(ConfigNode n, Dictionary<string, ConfigNode> byId, string key)
    {
        string own = n[key].AsString("");
        if (own.Length > 0) return own;
        foreach (string parent in n["inherit"].AsStringList())
        {
            if (byId.TryGetValue(parent, out ConfigNode? p))
            {
                string inherited = Field(p, byId, key);
                if (inherited.Length > 0) return inherited;
            }
        }
        return "";
    }

    private static void FindOutput(CraftRecipe recipe, CraftingSettings settings)
    {
        // 1. The host's (and the default file's) list.
        if (settings.Outputs.TryGetValue(recipe.Id, out CraftOutput? listed) && listed != null && listed.Id.Length > 0)
        {
            string type = NormalizeType(listed.Type);
            bool known = type switch
            {
                "Item" => ItemCatalog.Get(listed.Id) != null,
                "Ingredient" => ItemCatalog.Ingredients.ContainsKey(listed.Id),
                _ => true
            };
            if (!known)
            {
                log("CRAFT", CraftingSettingsFile.FileName + ": recipe " + recipe.Id + " makes '" + listed.Id + "', which is not a " +
                    type.ToLowerInvariant() + " of the game (left out)");
                return;
            }
            recipe.Output = new CraftOutput { Type = NormalizeType(listed.Type), Id = listed.Id, Amount = Math.Max(1, listed.Amount) };
            recipe.OutputSource = CraftingSettingsFile.FileName;
            return;
        }

        // 2. The recipe name: strip "NEW_", then "fusion_" or "craft_".
        string name = recipe.Id;
        if (name.StartsWith("NEW_", StringComparison.Ordinal)) name = name.Substring(4);
        if (name.StartsWith("fusion_", StringComparison.Ordinal)) name = name.Substring(7);
        else if (name.StartsWith("craft_", StringComparison.Ordinal)) name = name.Substring(6);
        if (name != recipe.Id && ItemCatalog.Get(name) != null)
        {
            recipe.Output = new CraftOutput { Type = "Item", Id = name, Amount = 1 };
            recipe.OutputSource = "name";
            return;
        }

        // 3. A recipe that only hands in an ingredient pickup (the "convert_..." of the old crafting items): that ingredient.
        if (recipe.Goals.Count == 1 && recipe.Goals[0].Type == "collect" && recipe.Goals[0].Items.Count == 1)
        {
            ItemDef? pickup = ItemCatalog.Get(recipe.Goals[0].Items[0]);
            ItemActionEffect? gives = pickup == null ? null : ItemActions.Read(pickup, out _).FirstOrDefault(e => e.Kind == "ingredient");
            if (gives != null && gives.Id.Length > 0)
            {
                recipe.Output = new CraftOutput
                {
                    Type = "Ingredient",
                    Id = gives.Id,
                    Amount = Math.Max(1, gives.Amount) * recipe.Goals[0].Target
                };
                recipe.OutputSource = "ingredient pickup";
            }
        }
    }

    public static string NormalizeType(string? type)
    {
        if (string.Equals(type, "Ingredient", StringComparison.OrdinalIgnoreCase)) return "Ingredient";
        if (string.Equals(type, "Currency", StringComparison.OrdinalIgnoreCase)) return "Currency";
        return "Item";
    }
}
