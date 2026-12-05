using Lidgren.Network;

// Bytes for the Combat Sim messages. Field order matches the client's serializers
// (CombatSimResultSerializer, CombatSimPostPeriodDetailsSerializer, LeaderboardRowSerializer,
// LeaderboardRankSerializer, VagueRewardGroupSerializer, InstantLootSerializer, QuestRewardDataSerializer).
// Lists are Copper lists: a variable-length count, then each item.

static class CombatSimWire
{
    public const ushort MsgImmediateRewards = 601;
    public const ushort MsgStartAndJoin = 602;
    public const ushort MsgJoinFail = 603;
    public const ushort MsgRequestLeaderboard = 604;
    public const ushort MsgLeaderboard = 605;
    public const ushort MsgPostPeriodRewards = 606;
    public const ushort MsgRequestPostPeriod = 607;
    public const ushort MsgRequestVague = 608;
    public const ushort MsgVagueRewards = 609;
    public const ushort MsgFlockStart = 11736;

    public static bool Handles(ushort id) =>
        id == MsgStartAndJoin || id == MsgRequestLeaderboard || id == MsgRequestPostPeriod || id == MsgRequestVague;

    public static void WriteJoinFail(NetBuffer buf, string error)
    {
        buf.Write(MsgJoinFail);
        buf.Write(error ?? "");
    }

    public static void WriteImmediate(NetBuffer buf, CombatSimBoard.Result result, int gold, string currency, int ingredientAmount, string ingredient)
    {
        buf.Write(MsgImmediateRewards);
        WriteResult(buf, result);
        buf.WriteVariableUInt32(1u);
        WriteInstant(buf, gold, currency, ingredientAmount, ingredient);
        buf.WriteVariableUInt32(0u);
    }

    public static void WritePostPeriod(NetBuffer buf, CombatSimBoard.Claim claim, int gold, string currency, int ingredientAmount, string ingredient, string trailItem)
    {
        buf.Write(MsgPostPeriodRewards);
        WriteDetails(buf, claim);
        buf.WriteVariableUInt32(1u);
        WriteInstant(buf, gold, currency, ingredientAmount, ingredient);
        if (trailItem.Length > 0)
        {
            buf.WriteVariableUInt32(1u);
            buf.Write(trailItem);
        }
        else buf.WriteVariableUInt32(0u);
    }

    public static void WriteLeaderboard(NetBuffer buf, string mode, int period, int seed, int start, IReadOnlyList<CombatSimBoard.Row> page, CombatSimBoard.Rank rank)
    {
        buf.Write(MsgLeaderboard);
        buf.Write(mode ?? "");
        buf.Write(period);
        buf.Write(seed);
        buf.Write(start);
        buf.WriteVariableUInt32((uint)page.Count);
        foreach (CombatSimBoard.Row row in page) WriteRow(buf, row);
        buf.Write(rank.Index);
        buf.Write(rank.Total);
        buf.Write(rank.Row != null);
        if (rank.Row != null) WriteRow(buf, rank.Row);
    }

    public static void WriteVague(NetBuffer buf, string variantId, bool flock, CombatSimSettings.RewardRule rewards)
    {
        buf.Write(MsgVagueRewards);
        buf.Write(variantId ?? "");
        WriteRewardGroups(buf, rewards.Gold, rewards.Ingredient, rewards.IngredientAmount, "");
        WriteRewardGroups(buf, rewards.PeriodGold, rewards.Ingredient, rewards.PeriodIngredient, rewards.Trail);
    }

    public static void WriteFlockStart(NetBuffer buf, byte[] senderAccount, string senderName, int senderRank, byte[] flockId, string flockName, string variantId, string procId, string serverName)
    {
        buf.Write(MsgFlockStart);
        InventoryWire.WriteGeneralId(buf, senderAccount);
        buf.Write(senderName ?? "");
        buf.Write(senderRank);
        InventoryWire.WriteGeneralId(buf, flockId);
        buf.Write(flockName ?? "");
        buf.Write(variantId ?? "");
        buf.Write(procId ?? "");
        buf.Write(serverName ?? "");
    }

    private static void WriteResult(NetBuffer buf, CombatSimBoard.Result result)
    {
        buf.Write(result.Mode);
        buf.Write(result.Version);
        buf.Write(result.Period);
        buf.Write(result.Seed);
        buf.Write(result.Timestamp.Ticks);
        buf.Write(result.PilotRank);
        buf.Write(result.PlaneClass);
        buf.Write(result.ProgressA);
        buf.Write(result.ProgressB);
        buf.Write(result.ProgressC);
        buf.Write(result.Xp);
        buf.Write(result.TimePlayed);
    }

    private static void WriteDetails(NetBuffer buf, CombatSimBoard.Claim claim)
    {
        buf.Write(claim.Mode);
        buf.Write(claim.Version);
        buf.Write(claim.Period);
        buf.Write(claim.Seed);
        buf.Write(claim.Rank);
        buf.Write(claim.Percentile);
        buf.Write(claim.ProgressA);
        buf.Write(claim.ProgressB);
        buf.Write(claim.ProgressC);
        buf.Write(claim.Xp);
        buf.Write(claim.TimePlayed);
        buf.Write(claim.PilotRank);
        buf.Write(claim.PlaneClass);
    }

    private static void WriteRow(NetBuffer buf, CombatSimBoard.Row row)
    {
        InventoryWire.WriteGeneralId(buf, row.RacerId);
        buf.Write(row.ModeHash);
        buf.Write(row.Period);
        buf.Write(row.Version);
        buf.Write(row.Seed);
        buf.Write(row.Value0);
        buf.Write(row.Value1);
        buf.Write(row.Value2);
        buf.Write(row.Value3);
        buf.Write(row.Value4);
        buf.Write(row.Value5);
        buf.Write(row.Value6);
        buf.Write(row.Value7);
        buf.Write(row.Name ?? "");
        buf.Write(row.ModifiedUnix);
    }

    private static void WriteInstant(NetBuffer buf, int gold, string currency, int ingredientAmount, string ingredient)
    {
        buf.Write(0);
        buf.Write(0);
        buf.Write(gold > 0 ? currency : "");
        buf.Write(gold > 0 ? gold : 0);
        buf.Write(ingredientAmount > 0 ? ingredient : "");
        buf.Write(ingredientAmount > 0 ? ingredientAmount : 0);
        buf.Write(0);
        buf.Write(0);
        buf.Write("");
        buf.Write("");
        buf.Write("");
        buf.Write("");
    }

    // QuestRewardType: Currency = 5, Ingredient = 7, Item = 0. Slot byte 0 = no slot.
    private static void WriteRewardGroups(NetBuffer buf, int gold, string ingredient, int ingredientAmount, string trail)
    {
        int count = (gold > 0 ? 1 : 0) + (ingredientAmount > 0 && ingredient.Length > 0 ? 1 : 0) + (trail.Length > 0 ? 1 : 0);
        buf.WriteVariableUInt32(count == 0 ? 0u : 1u);
        if (count == 0) return;
        buf.Write("rewards");
        buf.Write(count);
        if (gold > 0) WriteQuestReward(buf, 5, "gold", gold);
        if (ingredientAmount > 0 && ingredient.Length > 0) WriteQuestReward(buf, 7, ingredient, ingredientAmount);
        if (trail.Length > 0) WriteQuestReward(buf, 0, trail, 1);
    }

    private static void WriteQuestReward(NetBuffer buf, byte type, string id, int data)
    {
        buf.Write(type);
        buf.Write(id);
        buf.Write(data);
        buf.Write((byte)0);
        buf.Write(1f);
        buf.Write("");
    }
}
