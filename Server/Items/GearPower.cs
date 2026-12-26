// How strong the gear of a plane is, for the enemy AI that goes for the best equipped pilot (AiBrainFile.TargetPriority "strongestGear",
// Enemies.Targeting.cs). The Meowza of the old versions went for the pilots whose items were overloaded, to make them lose the gear; here
// "overloaded" is the Workshop's supercharge (an equipped item with a Condition above 0) and "more powerful" the tier of the items.
// One number: the supercharged items count first, the sum of the tiers of the equipped items breaks the ties.
public static class GearPower
{
    // What one supercharged item is worth next to the tiers (a plane has 4 gear slots of tier 10 at most, so 100 is out of their reach).
    public const int SuperchargedWeight = 100;

    public static int Of(StoredInventory plane)
    {
        int supercharged = 0;
        int tiers = 0;
        foreach (StoredItem item in plane.Equipped.Values)
        {
            if (item.Condition > 0) supercharged++;
            ItemDef? def = ItemCatalog.Get(item.DefId);
            if (def != null && def.Tier > 0) tiers += def.Tier;
        }
        return supercharged * SuperchargedWeight + tiers;
    }
}
