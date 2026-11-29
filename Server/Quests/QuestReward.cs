// What a quest of the Pub pays (quests.json): plane XP, pilot XP, a currency and ingredients (the bounties' steels). The item,
// when there is one, is drawn from a loot table at hand-in.
public sealed class QuestReward
{
    public int PlaneXp;
    public int PilotXp;
    public string CurrencyId = "";
    public int Currency;
    public List<(string Id, int Amount)> Ingredients = new List<(string Id, int Amount)>();
    public string ItemTable = "";
    public int ItemTier = 1;

    public override string ToString()
    {
        var parts = new List<string>();
        if (PlaneXp > 0) parts.Add("+" + PlaneXp + " plane XP");
        if (PilotXp > 0) parts.Add("+" + PilotXp + " pilot XP");
        if (Currency > 0) parts.Add("+" + Currency + " " + CurrencyId);
        foreach ((string id, int amount) in Ingredients) parts.Add("+" + amount + " " + id);
        return string.Join(", ", parts);
    }
}
