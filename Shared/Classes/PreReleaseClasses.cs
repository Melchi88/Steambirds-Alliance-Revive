// The game's pre-release plane classes: Big Bird ("bigbird") and Angler ("angler"), marked preRelease in "playerclasses" of every
// client build from 190426 to 201219. The client drops them when it loads its config (SBConfig.IsPreReleaseContentRestricted is
// always true); Steambirds Quieter 1.32.0 loads them, hidden in the hangar until the account has their unlock item
// (QuieterPlugin\PreReleasePlanes.cs). The host gives that item (starting unlocks, Edit account, a redeem code): no rule of the
// game ever unlocks them, and the server's "All classes unlocked" leaves them out.
//
// Compiled into the server (unlock items of the accounts), the launcher (the unlock pills) and the plugin (the client's
// PlayerClassConfig.unlockItemId), so the three agree. Written in C# 7.3 for the plugin (net46): block namespace, no newer syntax.
namespace SteambirdsShared
{
    public static class PreReleaseClasses
    {
        // Unlock item of a plane class. A released class keeps the game's unlockItemId ("playerclass_" + id when it has none).
        // A pre-release class always unlocks with "playerclass_" + its id: the game gives Big Bird "playerclass_daggerknight",
        // Dagger Knight's own item, so every Dagger Knight pilot would also get Big Bird.
        public static string UnlockItem(string classId, string gameUnlockItem, bool preRelease)
        {
            if (preRelease || string.IsNullOrEmpty(gameUnlockItem)) return "playerclass_" + classId;
            return gameUnlockItem;
        }
    }
}
