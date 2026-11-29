using Lidgren.Network;

// Crafting at the Workshop (WorkshopUI, quest giver "crafter"). Flow of the client:
//  1. Docking sends ServerEnterQuestGiver("crafter"); the window opens when ClientReceiveGiverQuests of that giver arrives. The
//     answer lists every recipe (CraftingRecipes); the client hides the ones it should not show (QuestInstance.ShouldShowInCraftingUI:
//     a recipe that needs an equippable item stays hidden while the player has none, unless "Show all recipes" is on).
//  2. The recipe window asks ServerRequestQuestRewards(recipeId) for "Crafts into:" -> ClientReceiveQuestRewards.
//  3. "Craft" (after the confirmation box): ServerAcceptQuestAtGiver[WithLocatedItems](giver, recipe, positions) for a recipe
//     not started, ServerCheckQuestAtGiver[WithLocatedItems] for one in progress. The positions are the equippable items the
//     player picked (from the plane or the storage; the message does not say which, so the plane is tried first).
//  4. The server pays the goals (ingredients and currencies from the wallet, items from the picked positions, other items from the
//     plane cargo and then the storage), gives the output (pristine, never supercharged, like the confirmation box says) and
//     answers ClientReceiveQuestCompletionInfo (the "Crafted:" splash) and ClientReceivePlayerQuests.
// A recipe with partialCompletionAllowed goals keeps what was paid (inventory.json "craftingProgress") until it is complete.
public static class CraftingHandler
{
    private static Action<string, string> log = (_, _) => { };

    public static void Start(Action<string, string> log)
    {
        CraftingHandler.log = log;
        CraftingSettingsFile.Start(log);
        CraftingRecipes.Start(log);
    }


    // Quest messages of the Workshop. The Pilot's Pub ("tavern") and the other quest messages stay with Game.
    public static bool Handle(NetServer server, NetIncomingMessage msg, ushort msgId, string role)
    {
        switch (msgId)
        {
            case CraftingWire.MsgServerRequestGiverQuests:
            case CraftingWire.MsgServerEnterQuestGiver:
            {
                long start = msg.Position;
                string giver = msg.ReadString() ?? "";
                if (giver != CraftingRecipes.WorkshopGiver)
                {
                    msg.Position = start;
                    return false;
                }
                SendWorkshop(server, msg.SenderConnection, role, msgId == CraftingWire.MsgServerEnterQuestGiver);
                return true;
            }
            case CraftingWire.MsgServerRequestQuestRewards:
            {
                long start = msg.Position;
                string questId = msg.ReadString() ?? "";
                CraftRecipe? recipe = CraftingRecipes.Get(questId);
                if (recipe == null)
                {
                    msg.Position = start;
                    return false;
                }
                CraftOutput? output = CraftingRecipes.IsEnabled(recipe) ? recipe.Output : null;
                Send(server, msg.SenderConnection, m => CraftingWire.WriteQuestRewards(m, questId, output));
                return true;
            }
            case CraftingWire.MsgServerAcceptQuestAtGiver:
            case CraftingWire.MsgServerCheckQuestAtGiver:
            case CraftingWire.MsgServerAcceptQuestAtGiverWithLocatedItems:
            case CraftingWire.MsgServerCheckQuestAtGiverWithLocatedItems:
            {
                long start = msg.Position;
                string giver = msg.ReadString() ?? "";
                string questId = msg.ReadString() ?? "";
                if (CraftingRecipes.Get(questId) == null)
                {
                    msg.Position = start;
                    return false;
                }
                bool located = msgId == CraftingWire.MsgServerAcceptQuestAtGiverWithLocatedItems ||
                               msgId == CraftingWire.MsgServerCheckQuestAtGiverWithLocatedItems;
                List<InvPos> positions = located ? CraftingWire.ReadPositions(msg) : new List<InvPos>();
                Craft(server, msg.SenderConnection, role, giver, questId, positions);
                return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ the recipe list

    private static void SendWorkshop(NetServer server, NetConnection connection, string role, bool docked)
    {
        List<CraftRecipe> recipes = CraftingRecipes.Enabled(CraftingRecipes.WorkshopGiver);
        List<string> ids = recipes.Select(r => r.Id).ToList();
        // The player's progress first, so the window opens with the right "acquired" state.
        int inProgress = PlayerQuests.Send(server, connection, null);
        Send(server, connection, m => CraftingWire.WriteGiverQuests(m, CraftingRecipes.WorkshopGiver, ids));
        log("CRAFT", "[" + role + "] " + (docked ? "docked at the Workshop" : "asked for the Workshop recipes") + ": " + ids.Count +
            " recipe(s) sent" + (inProgress > 0 ? ", " + inProgress + " quest(s) in progress" : "") +
            (CraftingSettingsFile.Current.CraftingEnabled ? "" : " (crafting is off in " + CraftingSettingsFile.FileName + ")"));
    }

    // Recipes paid in part, for ClientReceivePlayerQuests (Quests\PlayerQuests.cs adds the Pub quests).
    public static List<CraftingWire.Progress> CurrentProgress()
    {
        Dictionary<string, List<float>> saved = InventoryStore.Read(d => d.CraftingProgress.ToDictionary(p => p.Key, p => p.Value.ToList()));
        var list = new List<CraftingWire.Progress>();
        foreach (KeyValuePair<string, List<float>> p in saved)
        {
            CraftRecipe? recipe = CraftingRecipes.Get(p.Key);
            if (recipe == null) continue;
            float[] paid = new float[recipe.Goals.Count];
            for (int i = 0; i < paid.Length && i < p.Value.Count; i++) paid[i] = p.Value[i];
            list.Add(new CraftingWire.Progress { Key = recipe.Id, ConfigId = recipe.Id, Giver = recipe.Giver, Paid = paid });
        }
        return list;
    }

    // ------------------------------------------------------------------ crafting

    private sealed class Take
    {
        public string CharacterId = "";
        public InvPos Pos;
        public StoredItem Item = null!;
    }

    private sealed class Outcome
    {
        public string Refused = "";                       // reason shown in the chat; "" = done
        public List<Take> Taken = new List<Take>();
        public Dictionary<string, int>? Ingredients;      // whole wallet after the change
        public Dictionary<string, int>? Currencies;       // whole wallet after the change
        public bool Complete;
        public List<Take> Given = new List<Take>();       // output items placed (Item = new item)
        public List<int> Audits = new List<int>();
        public string Paid = "";
    }

    private static void Craft(NetServer server, NetConnection connection, string role, string giver, string recipeId, List<InvPos> positions)
    {
        string tag = "[" + role + "]";
        CraftRecipe? recipe = CraftingRecipes.Get(recipeId);
        if (recipe == null || !CraftingRecipes.IsEnabled(recipe) || recipe.Output == null)
        {
            Refuse(server, connection, tag, recipeId, "this recipe is not available on this server", "turned off or no output");
            return;
        }
        if (giver != recipe.Giver)
        {
            Refuse(server, connection, tag, recipeId, "this recipe is crafted at the Workshop", "asked at giver '" + giver + "'");
            return;
        }
        CraftOutput output = recipe.Output;
        string? planeId = Game.GetPlaneCharacterId(connection);

        Outcome result = InventoryStore.Change(d => Pay(d, recipe, output, planeId, positions));
        if (result.Refused.Length > 0)
        {
            Refuse(server, connection, tag, recipeId, result.Refused, result.Paid);
            PlayerQuests.Send(server, connection, null);
            return;
        }

        foreach (Take t in result.Taken)
            Send(server, connection, m => InventoryWire.WriteClientRemoveInventoryItem(m, t.CharacterId, t.Pos));
        if (result.Ingredients != null)
        {
            Dictionary<string, int> wallet = result.Ingredients;
            Send(server, connection, m => InventoryWire.WriteClientUpdateIngredients(m, wallet, null));
        }
        if (result.Currencies != null) InventoryHandler.SendCurrencies(server, connection, result.Currencies);
        for (int i = 0; i < result.Given.Count; i++)
        {
            Take g = result.Given[i];
            int audit = result.Audits[i];
            Send(server, connection, m => InventoryWire.WriteClientInvAdd(m, g.CharacterId, g.Item, g.Pos, 0f, 0f, audit));
        }

        PlayerQuests.Send(server, connection, result.Complete ? new[] { recipe.Id } : null);
        if (result.Complete) Send(server, connection, m => CraftingWire.WriteQuestCompletion(m, recipe.Id, output));

        log("CRAFT", tag + " " + recipe.Id + (result.Complete ? " crafted -> " + output : " paid in part (in progress)") +
            " | paid: " + (result.Paid.Length > 0 ? result.Paid : "nothing"));
    }

    // Checks and pays the recipe inside the inventory lock. Nothing changes when it is refused.
    private static Outcome Pay(InventorySaveData d, CraftRecipe recipe, CraftOutput output, string? planeId, List<InvPos> positions)
    {
        var o = new Outcome();
        InvAccess? plane = InventoryStore.Resolve(d, planeId);
        InvAccess storage = InventoryStore.Resolve(d, d.StorageCharacterId)!;

        float[] before = new float[recipe.Goals.Count];
        if (d.CraftingProgress.TryGetValue(recipe.Id, out List<float>? saved))
            for (int i = 0; i < before.Length && i < saved.Count; i++) before[i] = saved[i];
        float[] after = (float[])before.Clone();

        var takes = new List<(InvAccess Inv, InvPos Pos, StoredItem Item)>();
        var usedItems = new HashSet<string>(StringComparer.Ordinal);
        var ingredientCost = new Dictionary<string, int>(StringComparer.Ordinal);
        var currencyCost = new Dictionary<string, int>(StringComparer.Ordinal);
        var paidText = new List<string>();
        bool paidAnything = false;

        for (int i = 0; i < recipe.Goals.Count; i++)
        {
            CraftGoal goal = recipe.Goals[i];
            int need = Math.Max(0, goal.Target - (int)Math.Round(before[i]));
            if (need == 0) continue;
            int paid = 0;
            switch (goal.Type)
            {
                case "ingredient":
                {
                    int have = (d.Ingredients.TryGetValue(goal.Ingredient, out int v) ? v : 0) - (ingredientCost.TryGetValue(goal.Ingredient, out int c) ? c : 0);
                    paid = Math.Min(Math.Max(0, have), need);
                    if (!goal.Partial && paid < need) paid = 0;
                    if (paid > 0) ingredientCost[goal.Ingredient] = (ingredientCost.TryGetValue(goal.Ingredient, out int sum) ? sum : 0) + paid;
                    break;
                }
                case "currency":
                {
                    int have = InventoryStore.Currency(d, goal.Currency) - (currencyCost.TryGetValue(goal.Currency, out int c) ? c : 0);
                    paid = Math.Min(Math.Max(0, have), need);
                    if (!goal.Partial && paid < need) paid = 0;
                    if (paid > 0) currencyCost[goal.Currency] = (currencyCost.TryGetValue(goal.Currency, out int sum) ? sum : 0) + paid;
                    break;
                }
                case "collect":
                {
                    List<(InvAccess Inv, InvPos Pos, StoredItem Item)> found = FindItems(goal, need, plane, storage, positions, usedItems);
                    paid = found.Count;
                    if (!goal.Partial && paid < need) paid = 0;
                    else
                    {
                        foreach (var f in found.Take(paid)) { takes.Add(f); usedItems.Add(f.Item.Id); }
                    }
                    break;
                }
            }

            if (!goal.Partial && paid < need)
            {
                o.Refused = "you are missing " + (need - paid) + " " + GoalName(goal);
                return o;
            }
            if (paid > 0)
            {
                paidAnything = true;
                paidText.Add(paid + " " + GoalName(goal));
            }
            after[i] += paid;
        }

        bool complete = true;
        for (int i = 0; i < recipe.Goals.Count; i++)
            if (after[i] + 0.001f < recipe.Goals[i].Target) complete = false;
        o.Paid = string.Join(", ", paidText);
        if (!complete && !paidAnything)
        {
            o.Refused = "you have none of the materials this recipe still needs";
            return o;
        }

        // Room for the output: free cargo slots of the plane and of the storage, plus the slots the payment frees.
        if (complete && output.Type == "Item")
        {
            int free = (plane != null ? plane.Cargo.Count(s => s == null) : 0) + storage.Cargo.Count(s => s == null) +
                       takes.Count(t => t.Pos.Location == InvPos.LocCargo);
            if (plane != null && ReferenceEquals(plane.Cargo, storage.Cargo)) free = storage.Cargo.Count(s => s == null) + takes.Count(t => t.Pos.Location == InvPos.LocCargo);
            if (free < output.Amount)
            {
                o.Refused = "there is no room for the crafted item: free a slot in the cargo or the storage";
                return o;
            }
        }

        // Pay.
        foreach (var t in takes)
        {
            InventoryStore.Set(t.Inv, t.Pos, null);
            o.Taken.Add(new Take { CharacterId = t.Inv.CharacterId, Pos = t.Pos, Item = t.Item });
        }
        foreach (KeyValuePair<string, int> c in ingredientCost) InventoryStore.AddIngredient(d, c.Key, -c.Value);
        foreach (KeyValuePair<string, int> c in currencyCost) InventoryStore.AddCurrency(d, c.Key, -c.Value);

        // Give.
        if (complete)
        {
            switch (output.Type)
            {
                case "Ingredient":
                    InventoryStore.AddIngredient(d, output.Id, output.Amount);
                    break;
                case "Currency":
                    InventoryStore.AddCurrency(d, output.Id, output.Amount);
                    break;
                default:
                    for (int n = 0; n < output.Amount; n++)
                    {
                        InvAccess target = plane != null && InventoryStore.FirstFreeCargo(plane).Valid ? plane : storage;
                        InvPos pos = InventoryStore.FirstFreeCargo(target);
                        if (!pos.Valid) break;                       // cannot happen: the room was counted above
                        StoredItem item = InventoryStore.NewItem(output.Id);
                        InventoryStore.Set(target, pos, item);
                        o.Given.Add(new Take { CharacterId = target.CharacterId, Pos = pos, Item = item });
                        o.Audits.Add(InventoryStore.NextAudit(d));
                    }
                    break;
            }
            d.CraftingProgress.Remove(recipe.Id);
        }
        else
        {
            d.CraftingProgress[recipe.Id] = after.ToList();
        }

        if (ingredientCost.Count > 0 || (complete && output.Type == "Ingredient")) o.Ingredients = new Dictionary<string, int>(d.Ingredients);
        if (currencyCost.Count > 0 || (complete && output.Type == "Currency")) o.Currencies = new Dictionary<string, int>(d.Currencies);
        o.Complete = complete;
        return o;
    }

    // Items for a collect goal: first the positions the player picked (plane, then storage), then the plane cargo and the storage
    // (never a favorite, never the same item twice).
    private static List<(InvAccess Inv, InvPos Pos, StoredItem Item)> FindItems(CraftGoal goal, int need, InvAccess? plane, InvAccess storage,
        List<InvPos> positions, HashSet<string> usedItems)
    {
        var found = new List<(InvAccess Inv, InvPos Pos, StoredItem Item)>();
        bool Fits(StoredItem? item) => item != null && goal.Items.Contains(item.DefId) && !usedItems.Contains(item.Id) &&
                                       !found.Any(f => f.Item.Id == item.Id);

        foreach (InvPos pos in positions)
        {
            if (found.Count >= need) break;
            if (pos.Location == InvPos.LocPermanent) continue;
            foreach (InvAccess? inv in new[] { plane, storage })
            {
                if (inv == null) continue;
                StoredItem? item = InventoryStore.Get(inv, pos);
                if (!Fits(item)) continue;
                found.Add((inv, pos, item!));
                break;
            }
        }

        foreach (InvAccess? inv in new[] { plane, storage })
        {
            if (inv == null || (inv == storage && plane != null && ReferenceEquals(plane.Cargo, storage.Cargo))) continue;
            for (int i = 0; i < inv.Cargo.Count && found.Count < need; i++)
            {
                StoredItem? item = inv.Cargo[i];
                if (item == null || item.Favorite || !Fits(item)) continue;
                found.Add((inv, InvPos.CargoAt(i), item));
            }
        }
        return found;
    }

    private static string GoalName(CraftGoal goal)
    {
        return goal.Type switch
        {
            "ingredient" => goal.Ingredient,
            "currency" => goal.Currency,
            _ => string.Join(" or ", goal.Items)
        };
    }

    private static void Refuse(NetServer server, NetConnection connection, string tag, string recipeId, string text, string detail)
    {
        WorldObjects.SendChat(server, connection, "Crafting: " + text + ".");
        log("CRAFT", tag + " " + recipeId + " refused: " + text + (detail.Length > 0 ? " (" + detail + ")" : ""));
    }

    private static void Send(NetServer server, NetConnection? connection, Action<NetOutgoingMessage> write)
    {
        if (connection == null || connection.Status != NetConnectionStatus.Connected) return;
        NetOutgoingMessage message = server.CreateMessage();
        write(message);
        server.SendMessage(message, connection, NetDeliveryMethod.ReliableOrdered, 0);
    }
}
