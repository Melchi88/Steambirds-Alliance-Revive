using Lidgren.Network;

// Bytes of the quest messages the Workshop crafting uses. Field order read from the client's serializers
// (Assembly-CSharp: GiverQuestsSerializer, GiverQuestDataSerializer, PlayerQuestsSerializer, PlayerQuestDataSerializer,
// PrevQuestsSerializer, PrevQuestDataSerializer, DictionaryStringBoolSerializer, ListQuestRewardDataCopperSerializer,
// QuestRewardDataSerializer, ListInstantLootCopperSerializer, InstantLootSerializer, ListstringCopperSerializer).
//
// Quest dictionaries write an Int32 count; generated List<T> serializers write (count + 1) as a variable uint (0 = null).
// DateTimes are their Ticks (Int64). The client never reads configHash, so it goes as 0. A permanent quest (every recipe)
// uses its config id as the instance id and is always visible (PermanentQuestInstance: MinValue..MaxValue).
public static class CraftingWire
{
    public const ushort MsgClientReceivePlayerQuests = 54090;      // Dictionary<string, PlayerQuestData>, Dictionary<string, PlayerPreviousQuestData>, Dictionary<string, bool>
    public const ushort MsgServerAcceptQuestAtGiverWithLocatedItems = 54188;  // string giverId, string questId, List<InventoryPosition>
    public const ushort MsgServerCheckQuestAtGiverWithLocatedItems = 54189;   // same
    public const ushort MsgServerRequestGiverQuests = 54191;       // string giverId
    public const ushort MsgClientReceiveGiverQuests = 54192;       // string giverId, Dictionary<string, GiverQuestData>
    public const ushort MsgServerCheckQuestAtGiver = 54193;        // string giverId, string questId
    public const ushort MsgServerAcceptQuestAtGiver = 54194;       // string giverId, string questId
    public const ushort MsgServerEnterQuestGiver = 54195;          // string giverId
    public const ushort MsgClientReceiveQuestCompletionInfo = 54196;  // string questId, List<InstantLoot>, List<string> itemRewards
    public const ushort MsgServerRequestQuestRewards = 54197;      // string questId
    public const ushort MsgClientReceiveQuestRewards = 54198;      // string questId, List<QuestRewardData>

    private static readonly long EndOfTime = DateTime.MaxValue.Ticks;

    // One quest of the player (PlayerQuestData): a crafting recipe paid in part or a Pub quest. Key = instance id: the config id
    // for a permanent quest, "Q-<configId>-i-<seed>" for the others (QuestInstance.CalcInstanceQuestId).
    public sealed class Progress
    {
        public string Key = "";
        public string ConfigId = "";
        public int Seed;
        public string Giver = "";
        public float[] Paid = Array.Empty<float>();
        public long EndTicks = DateTime.MaxValue.Ticks;       // a recipe never ends; a Pub quest ends with its offer
    }

    // One offer of a giver (GiverQuestData). A permanent quest (recipe) has seed 0 and is always visible; an offer of the Pub has
    // its day as seed and the day's window.
    public sealed class Offer
    {
        public string Key = "";
        public string ConfigId = "";
        public int Seed;
        public long StartTicks;
        public long EndTicks = DateTime.MaxValue.Ticks;
    }

    public static void WriteGiverQuests(NetBuffer buf, string giverId, IReadOnlyList<string> recipeIds)
    {
        WriteGiverQuests(buf, giverId, recipeIds.Select(id => new Offer { Key = id, ConfigId = id }).ToList());
    }

    public static void WriteGiverQuests(NetBuffer buf, string giverId, IReadOnlyList<Offer> offers)
    {
        buf.Write(MsgClientReceiveGiverQuests);
        buf.Write(giverId);
        buf.Write(offers.Count);
        foreach (Offer o in offers)
        {
            buf.Write(o.Key);              // key: the instance id
            buf.Write(o.ConfigId);         // GiverQuestData.configId
            buf.Write(0);                  // configHash
            buf.Write(o.Seed);             // seed
            buf.Write(o.StartTicks);       // startTime
            buf.Write(o.EndTicks);         // endTime
        }
    }

    // The whole quest state of the player (the client replaces its dictionaries): current quests, history (prevQuests: quest id
    // -> time and success) and the outcomes of the quests that just left the list ("true" = not shown as abandoned).
    public static void WritePlayerQuests(NetBuffer buf, IReadOnlyList<Progress> current,
        IReadOnlyDictionary<string, (long Ticks, bool Successful)> previous, IReadOnlyDictionary<string, bool> outcomes)
    {
        long now = DateTime.UtcNow.Ticks;
        buf.Write(MsgClientReceivePlayerQuests);

        buf.Write(current.Count);
        foreach (Progress p in current)
        {
            buf.Write(p.Key);
            buf.Write(p.ConfigId);         // configId
            buf.Write(0);                  // configHash
            buf.Write(p.Seed);             // seed
            buf.Write(0L);                 // startTime
            buf.Write(p.EndTicks);         // endTime: the client hides the quest after it (QuestInstance.IsVisible)
            buf.Write(p.Giver);            // completeAtGiver
            buf.Write(now);                // playerStartTime
            buf.Write(p.Paid.Length);      // goalProgress
            foreach (float f in p.Paid) buf.Write(f);
            buf.Write(0);                  // triggeredEvents
        }

        buf.Write(previous.Count);
        foreach (KeyValuePair<string, (long Ticks, bool Successful)> c in previous)
        {
            buf.Write(c.Key);
            buf.Write(c.Value.Ticks);      // lastTime
            buf.Write(c.Value.Successful); // successful
        }

        buf.Write(outcomes.Count);
        foreach (KeyValuePair<string, bool> c in outcomes)
        {
            buf.Write(c.Key);
            buf.Write(c.Value);
        }
    }

    // "Crafts into:" of the recipe window.
    public static void WriteQuestRewards(NetBuffer buf, string questId, CraftOutput? output)
    {
        buf.Write(MsgClientReceiveQuestRewards);
        buf.Write(questId);
        if (output == null)
        {
            buf.WriteVariableUInt32(1u);   // empty list
            return;
        }
        buf.WriteVariableUInt32(2u);       // one reward
        buf.Write((byte)ProgressionMessages.RewardTypeIndex(output.Type));
        buf.Write(output.Id);
        buf.Write(output.Amount);          // data
        buf.Write((byte)0);                // slot: none
        buf.Write(1f);                     // probWeight
        buf.Write("");                     // probCategory
    }

    // Rewards of a Pub quest for the quest window: plane XP, pilot XP, a currency and ingredients (the item is a random roll: not listed).
    public static void WriteQuestRewards(NetBuffer buf, string questId, QuestReward r)
    {
        var rewards = new List<(string Type, string Id, int Data)>();
        if (r.PlaneXp > 0) rewards.Add(("PlaneXp", "", r.PlaneXp));
        if (r.PilotXp > 0) rewards.Add(("PilotXp", "", r.PilotXp));
        if (r.Currency > 0 && r.CurrencyId.Length > 0) rewards.Add(("Currency", r.CurrencyId, r.Currency));
        foreach ((string id, int amount) in r.Ingredients) rewards.Add(("Ingredient", id, amount));
        buf.Write(MsgClientReceiveQuestRewards);
        buf.Write(questId);
        buf.WriteVariableUInt32((uint)(rewards.Count + 1));
        foreach ((string type, string id, int data) in rewards)
        {
            buf.Write((byte)ProgressionMessages.RewardTypeIndex(type));
            buf.Write(id);
            buf.Write(data);
            buf.Write((byte)0);            // slot: none
            buf.Write(1f);                 // probWeight
            buf.Write("");                 // probCategory
        }
    }

    // The reward splash of a Pub quest: InstantLoots (the first with XP, currency and the first ingredient; one more per other
    // ingredient: an InstantLoot holds one ingredient) and the items.
    public static void WriteQuestCompletion(NetBuffer buf, string questId, QuestReward r, IReadOnlyList<string> items)
    {
        buf.Write(MsgClientReceiveQuestCompletionInfo);
        buf.Write(questId);
        int count = Math.Max(1, r.Ingredients.Count);
        buf.WriteVariableUInt32((uint)(count + 1));
        for (int i = 0; i < count; i++)
        {
            bool first = i == 0;
            (string Id, int Amount)? ing = i < r.Ingredients.Count ? r.Ingredients[i] : null;
            buf.Write(first ? r.PlaneXp : 0);
            buf.Write(first ? r.PilotXp : 0);
            buf.Write(first && r.Currency > 0 ? r.CurrencyId : "");
            buf.Write(first && r.Currency > 0 ? r.Currency : 0);
            buf.Write(ing?.Id ?? "");          // ingredient_id
            buf.Write(ing?.Amount ?? 0);       // ingredient_amount
            buf.Write(0);                      // unlocks
            buf.Write(0);                      // quests
            buf.Write("");                     // popupSetpiece
            buf.Write("");                     // conversation
            buf.Write("");                     // buff
            buf.Write("");                     // accountItem
        }
        ProgressionMessages.WriteStringList(buf, items);
    }

    // The "Crafted:" splash: items by id, ingredients and currencies as an InstantLoot.
    public static void WriteQuestCompletion(NetBuffer buf, string questId, CraftOutput output)
    {
        buf.Write(MsgClientReceiveQuestCompletionInfo);
        buf.Write(questId);
        bool instant = output.Type != "Item";
        buf.WriteVariableUInt32(instant ? 2u : 1u);
        if (instant)
        {
            buf.Write(0);                                                  // planeXp
            buf.Write(0);                                                  // pilotXp
            buf.Write(output.Type == "Currency" ? output.Id : "");         // currency_id
            buf.Write(output.Type == "Currency" ? output.Amount : 0);      // currency_amount
            buf.Write(output.Type == "Ingredient" ? output.Id : "");       // ingredient_id
            buf.Write(output.Type == "Ingredient" ? output.Amount : 0);    // ingredient_amount
            buf.Write(0);                                                  // unlocks
            buf.Write(0);                                                  // quests
            buf.Write("");                                                 // popupSetpiece
            buf.Write("");                                                 // conversation
            buf.Write("");                                                 // buff
            buf.Write("");                                                 // accountItem
        }
        var items = new List<string>();
        if (!instant) for (int i = 0; i < output.Amount; i++) items.Add(output.Id);
        ProgressionMessages.WriteStringList(buf, items);
    }

    // List<InventoryPosition> (generated list: count + 1).
    public static List<InvPos> ReadPositions(NetBuffer buf)
    {
        var list = new List<InvPos>();
        uint plusOne = buf.ReadVariableUInt32();
        for (uint i = 0; i + 1 < plusOne && i < 64; i++) list.Add(InventoryWire.ReadPosition(buf));
        return list;
    }
}
