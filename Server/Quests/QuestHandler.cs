using Lidgren.Network;

// Quests of the Pilot's Pub (UGUIQuestGiver, quest giver "tavern"). Flow of the client:
//  1. Docking sends ServerEnterQuestGiver("tavern"); the window opens with ClientReceiveGiverQuests. The window lists the offers
//     (GiverQuestData) and the quests taken whose completeAtGiver is the Pub (PlayerQuestData), and hides what the player cannot
//     take (QuestRequirementsConfig.IsSatisfied: plane level range of the current plane, "tut_complete" in prevQuests...).
//  2. Clicking an offer sends ServerAcceptQuestAtGiver(giver, instance id); clicking a quest taken sends ServerCheckQuestAtGiver
//     (hand it in). An autoComplete quest (the daily reward) is done on accept. The quest window asks ServerRequestQuestRewards.
//  3. Kills count on the server (EnemyKilled, from Enemies) and reach the client in ClientReceivePlayerQuests (goalProgress).
//     A collect goal ("Collect: Guard Turret": 3 Ambergris) drops its quest item from the goal's units (unitDropChance); the
//     client counts the items in the cargo. A kill with a "dungeon" only counts there; a squad bounty kill needs other players
//     nearby; an encounter or questComplete goal ("Special Mission: The Dig") is done when its dungeon is finished.
//  4. Handing in takes the collect items, pays the rewards (quests.json) and answers ClientReceiveQuestCompletionInfo.
// Offers: each day (quests.json dayStartsAtUtcHour) every player gets offersPerDay quests and bossOffersPerDay world-boss quests
// among the ones their plane level can take, the daily reward of the weekday, and every bounty whose event of the game's
// calendar (QuestEvents) runs now. The instance id carries the day ("Q-<configId>-i-<day>"), so a quest done comes back as a new
// instance on another day.
public static class QuestHandler
{
    private static Action<string, string> log = (_, _) => { };
    private static readonly DateTime Epoch = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static void Start(Action<string, string> log)
    {
        QuestHandler.log = log;
        QuestSettingsFile.Start(log);
        QuestCatalog.Start(log);
        FirstMission.Start(log);
        TutorialCampaign.Start(log);
    }

    public static bool Handle(NetServer server, NetIncomingMessage msg, ushort msgId, string role)
    {
        switch (msgId)
        {
            case CraftingWire.MsgServerRequestGiverQuests:
            case CraftingWire.MsgServerEnterQuestGiver:
            {
                long start = msg.Position;
                string giver = msg.ReadString() ?? "";
                if (giver != QuestCatalog.PubGiver || !QuestSettingsFile.Current.QuestsEnabled)
                {
                    msg.Position = start;
                    return false;
                }
                SendPub(server, msg.SenderConnection, role, msgId == CraftingWire.MsgServerEnterQuestGiver);
                return true;
            }
            case QuestGoalSources.MsgServerRequestQuestGoalSourceInfo:
                QuestGoalSources.Answer(server, msg.SenderConnection, role, msg);
                return true;
            case CraftingWire.MsgServerRequestQuestRewards:
            {
                long start = msg.Position;
                string questId = msg.ReadString() ?? "";
                QuestDef? def = QuestCatalog.Get(QuestCatalog.Parse(questId).ConfigId);
                if (def == null)
                {
                    msg.Position = start;
                    return false;
                }
                QuestReward reward = Rewards(def, PlaneLevel(msg.SenderConnection));
                Send(server, msg.SenderConnection, m => CraftingWire.WriteQuestRewards(m, questId, reward));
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
                (string configId, int seed) = QuestCatalog.Parse(questId);
                QuestDef? def = QuestCatalog.Get(configId);
                if (def == null || seed < 0)
                {
                    msg.Position = start;
                    return false;
                }
                bool accept = msgId == CraftingWire.MsgServerAcceptQuestAtGiver || msgId == CraftingWire.MsgServerAcceptQuestAtGiverWithLocatedItems;
                if (accept) Accept(server, msg.SenderConnection, role, def, seed, questId);
                else HandIn(server, msg.SenderConnection, role, def, questId);
                return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ offers

    // Day of the offers and its window (UTC).
    private static (int Day, DateTime Start, DateTime End) Today()
    {
        int hour = QuestSettingsFile.Current.DayStartsAtUtcHour;
        DateTime now = DateTime.UtcNow.AddHours(-hour);
        int day = (int)Math.Floor((now - Epoch).TotalDays);
        DateTime start = Epoch.AddDays(day).AddHours(hour);
        return (day, start, start.AddDays(1));
    }

    // Whether the quest is on offer now, and with which seed and window: the day for the Pub's daily quests and the daily reward
    // (on its weekday), the start day of the running event for a bounty.
    private static (int Seed, DateTime Start, DateTime End)? OfferNow(QuestDef def)
    {
        (int day, DateTime start, DateTime end) = Today();
        if (def.Kind == "daily")
            return def.DayOfWeek == (int)start.DayOfWeek ? (day, start, end) : null;
        if (def.Events.Count > 0)
        {
            DateTime now = DateTime.UtcNow;
            foreach (string e in def.Events)
            {
                (DateTime Start, DateTime End)? w = QuestEvents.ActiveAt(e, now);
                if (w != null) return ((int)Math.Floor((w.Value.Start - Epoch).TotalDays), w.Value.Start, w.Value.End);
            }
            return null;
        }
        return (day, start, end);
    }

    private static int PlaneLevel(NetConnection connection)
    {
        Accounts.SavedPlane? plane = Accounts.GetPlane(Game.GetPlaneCharacterId(connection));
        if (plane != null) return plane.Level;
        List<Accounts.SavedPlane> planes = Accounts.Planes();
        return planes.Count > 0 ? planes.Max(p => p.Level) : 1;
    }

    private static bool RequirementsMet(QuestDef def, int planeLevel, Accounts.AccountData d)
    {
        if (planeLevel < def.PlaneLevelMin || planeLevel > def.PlaneLevelMax) return false;
        // While the first mission is open, tut_complete is not done yet: the Pub stays closed until the convoys are gone.
        List<string> tutorialDone = TutorialCampaign.History(d.FinishedDungeons.Count > 0, d.Quests);
        foreach (string required in def.RequiredQuests)
        {
            if (tutorialDone.Contains(required)) continue;
            if (d.Quests.Done.Keys.Any(k => QuestCatalog.Parse(k).ConfigId == required)) continue;
            return false;
        }
        return true;
    }

    // The offers of now for this account: the daily ones are stable for the day (seeded by the day and the account).
    private static List<CraftingWire.Offer> Offers(NetConnection connection)
    {
        QuestSettings settings = QuestSettingsFile.Current;
        (int day, _, _) = Today();
        int level = PlaneLevel(connection);
        string account = Accounts.AccountIdText;
        return Accounts.Read(d =>
        {
            // The day's set is chosen first, among every quest the plane level can take, and only then are the quests already
            // taken or done today removed: taking or handing in a quest must not bring a new one in its place.
            var open = new List<(QuestDef Def, int Seed, DateTime Start, DateTime End)>();
            foreach (QuestDef q in QuestCatalog.All.Values.OrderBy(q => q.Id, StringComparer.Ordinal))
            {
                if (!RequirementsMet(q, level, d)) continue;
                var offer = OfferNow(q);
                if (offer != null) open.Add((q, offer.Value.Seed, offer.Value.Start, offer.Value.End));
            }
            var rng = new Random(day * 7919 + StableHash(account));
            var picked = new List<(QuestDef Def, int Seed, DateTime Start, DateTime End)>();
            picked.AddRange(open.Where(o => o.Def.Kind == "daily" || o.Def.IsBounty));
            picked.AddRange(open.Where(o => o.Def.Kind == "basic").OrderBy(_ => rng.Next()).Take(settings.OffersPerDay));
            picked.AddRange(open.Where(o => o.Def.Kind == "boss").OrderBy(_ => rng.Next()).Take(settings.BossOffersPerDay));
            var takenConfigs = new HashSet<string>(d.Quests.Active.Values.Select(a => a.ConfigId), StringComparer.Ordinal);
            picked.RemoveAll(o => takenConfigs.Contains(o.Def.Id) || d.Quests.Done.ContainsKey(QuestCatalog.InstanceId(o.Def.Id, o.Seed)));
            return picked.Select(o => new CraftingWire.Offer
            {
                Key = QuestCatalog.InstanceId(o.Def.Id, o.Seed),
                ConfigId = o.Def.Id,
                Seed = o.Seed,
                StartTicks = o.Start.Ticks,
                EndTicks = o.End.Ticks
            }).ToList();
        });
    }

    private static int StableHash(string text)
    {
        unchecked
        {
            int h = 23;
            foreach (char c in text) h = h * 31 + c;
            return h & 0x7FFFFFFF;
        }
    }

    private static void SendPub(NetServer server, NetConnection connection, string role, bool docked)
    {
        List<CraftingWire.Offer> offers = Offers(connection);
        int taken = PlayerQuests.Send(server, connection, null);
        Send(server, connection, m => CraftingWire.WriteGiverQuests(m, QuestCatalog.PubGiver, offers));
        log("QUEST", "[" + role + "] " + (docked ? "docked at the Pub" : "asked for the Pub quests") + ": " + offers.Count + " offer(s) (plane level " +
            PlaneLevel(connection) + ")" + (taken > 0 ? ", " + taken + " quest(s) in progress" : "") + ": " + string.Join(", ", offers.Select(o => o.ConfigId)));
    }

    // ------------------------------------------------------------------ accept and hand in

    private static void Accept(NetServer server, NetConnection connection, string role, QuestDef def, int seed, string instanceId)
    {
        string tag = "[" + role + "]";
        QuestSettings settings = QuestSettingsFile.Current;
        int level = PlaneLevel(connection);
        string refused = "";
        var offer = OfferNow(def);
        if (!settings.QuestsEnabled) refused = "quests are off on this server";
        else if (offer == null || offer.Value.Seed != seed) refused = "this offer is over: dock at the Pub again";
        else if (!Accounts.Read(d => d.Quests.Active.ContainsKey(instanceId)) && !Offers(connection).Any(o => o.Key == instanceId))
            refused = "the Pub does not offer this quest today";

        if (refused.Length == 0)
        {
            long endTicks = offer!.Value.End.AddHours(settings.ExtraHoursToFinish).Ticks;
            refused = Accounts.Change(d =>
            {
                d.Quests.DropExpired(DateTime.UtcNow.Ticks);
                if (d.Quests.Active.ContainsKey(instanceId)) return "";
                if (d.Quests.Done.ContainsKey(instanceId)) return def.Kind == "daily" ? "you already claimed today's reward" : "you already finished this quest";
                if (d.Quests.Active.Values.Any(a => a.ConfigId == def.Id)) return "you already have this quest";
                if (!def.AutoComplete && d.Quests.Active.Count >= settings.MaxActive) return "you already have " + settings.MaxActive + " quests: hand one in first";
                if (!RequirementsMet(def, level, d)) return "your plane cannot take this quest (plane level " + def.PlaneLevelMin + " to " + def.PlaneLevelMax + ")";
                if (def.AutoComplete) return "";
                d.Quests.Active[instanceId] = new ActiveQuest
                {
                    ConfigId = def.Id,
                    Seed = seed,
                    AcceptedTicks = DateTime.UtcNow.Ticks,
                    EndTicks = endTicks,
                    Progress = def.Goals.Select(_ => 0f).ToList()
                };
                return "";
            });
        }

        if (refused.Length > 0)
        {
            WorldObjects.SendChat(server, connection, "Quest: " + refused + ".");
            log("QUEST", tag + " " + instanceId + " not accepted: " + refused);
            PlayerQuests.Send(server, connection, null);
            return;
        }
        if (def.AutoComplete)
        {
            // The daily reward: no goal, done at once.
            Complete(server, connection, role, def, instanceId, 0);
            return;
        }
        log("QUEST", tag + " accepted " + instanceId + " (" + def.Kind + ", tier " + def.Tier + ": " + string.Join(", ", def.Goals.Select(Describe)) +
            "; ends " + offer!.Value.End.AddHours(settings.ExtraHoursToFinish).ToString("yyyy-MM-dd HH:mm") + " UTC)");
        PlayerQuests.Send(server, connection, null);
    }

    private static void HandIn(NetServer server, NetConnection connection, string role, QuestDef def, string instanceId)
    {
        string tag = "[" + role + "]";
        ActiveQuest? active = Accounts.Read(d => d.Quests.Active.TryGetValue(instanceId, out ActiveQuest? a) ? a : null);
        if (active == null)
        {
            log("QUEST", tag + " hand-in of " + instanceId + " refused: the quest is not taken");
            PlayerQuests.Send(server, connection, null);
            return;
        }
        if (active.EndTicks > 0 && active.EndTicks <= DateTime.UtcNow.Ticks)
        {
            WorldObjects.SendChat(server, connection, "Quest: the time to finish this quest is over.");
            log("QUEST", tag + " hand-in of " + instanceId + " refused: its time ended " + new DateTime(active.EndTicks, DateTimeKind.Utc).ToString("yyyy-MM-dd HH:mm") + " UTC");
            PlayerQuests.Send(server, connection, null);       // drops it and tells the client
            return;
        }

        // Kill, encounter and questComplete goals: the server's count. Collect goals: the items in the plane cargo, then the storage.
        var missing = new List<string>();
        for (int i = 0; i < def.Goals.Count; i++)
        {
            QuestGoalDef goal = def.Goals[i];
            if (goal.Type == "collect") continue;
            int have = i < active.Progress.Count ? (int)active.Progress[i] : 0;
            if (have >= goal.Target) continue;
            missing.Add(goal.Type == "questcomplete" || (goal.Type == "encounter" && goal.FinishDungeon.Length > 0)
                ? "finish " + goal.FinishDungeon
                : (goal.Target - have) + " more " + string.Join(" or ", goal.Units) + (goal.Dungeon.Length > 0 ? " in " + goal.Dungeon : ""));
        }
        string? planeId = Game.GetPlaneCharacterId(connection);
        var taken = new List<(string CharacterId, InvPos Pos)>();
        bool itemsOk = missing.Count == 0 && InventoryStore.Change(d =>
        {
            InvAccess? plane = InventoryStore.Resolve(d, planeId);
            InvAccess storage = InventoryStore.Resolve(d, d.StorageCharacterId)!;
            var plan = new List<(InvAccess Inv, InvPos Pos)>();
            foreach (QuestGoalDef goal in def.Goals.Where(g => g.Type == "collect"))
            {
                var found = new List<(InvAccess Inv, InvPos Pos)>();
                foreach (InvAccess? inv in new[] { plane, storage })
                {
                    if (inv == null || (inv == storage && plane != null && ReferenceEquals(plane.Cargo, storage.Cargo))) continue;
                    for (int c = 0; c < inv.Cargo.Count && found.Count < goal.Target; c++)
                    {
                        StoredItem? item = inv.Cargo[c];
                        if (item != null && goal.Items.Contains(item.DefId) && !plan.Any(p => p.Inv == inv && p.Pos.Index == c))
                            found.Add((inv, InvPos.CargoAt(c)));
                    }
                }
                if (found.Count < goal.Target)
                {
                    missing.Add((goal.Target - found.Count) + " more " + string.Join(" or ", goal.Items));
                    continue;
                }
                if (goal.ConsumeItems) plan.AddRange(found);
            }
            if (missing.Count > 0) return false;
            foreach ((InvAccess inv, InvPos pos) in plan)
            {
                InventoryStore.Set(inv, pos, null);
                taken.Add((inv.CharacterId, pos));
            }
            return true;
        });

        if (!itemsOk)
        {
            WorldObjects.SendChat(server, connection, "Quest not finished: " + string.Join(", ", missing) + ".");
            log("QUEST", tag + " hand-in of " + instanceId + " refused: missing " + string.Join(", ", missing));
            PlayerQuests.Send(server, connection, null);
            return;
        }
        foreach ((string characterId, InvPos pos) in taken)
            InventoryHandler.Send(server, connection, m => InventoryWire.WriteClientRemoveInventoryItem(m, characterId, pos));
        Complete(server, connection, role, def, instanceId, taken.Count);
    }

    // The quest is done: history, rewards, the splash.
    private static void Complete(NetServer server, NetConnection connection, string role, QuestDef def, string instanceId, int itemsTaken)
    {
        string tag = "[" + role + "]";
        Accounts.Change(d =>
        {
            d.Quests.Active.Remove(instanceId);
            d.Quests.Done[instanceId] = DateTime.UtcNow.Ticks;
            d.Quests.Completed++;
            return 0;
        });

        string? planeId = Game.GetPlaneCharacterId(connection);
        QuestReward r = Rewards(def, PlaneLevel(connection));
        if (r.PlaneXp > 0 && planeId != null) PilotProgression.AwardPlaneXp(server, connection, role, planeId, r.PlaneXp, false, "quest " + def.Id);
        if (r.PilotXp > 0)
        {
            Accounts.Change(d => PilotProgression.AddPilotXp(d, r.PilotXp));
            PilotProgression.SendPilotUpdate(server, connection);
        }
        if ((r.Currency > 0 && r.CurrencyId.Length > 0) || r.Ingredients.Count > 0)
        {
            (Dictionary<string, int> wallet, Dictionary<string, int> deltas) = InventoryStore.Change(d =>
            {
                var added = new Dictionary<string, int>(StringComparer.Ordinal);
                if (r.Currency > 0 && r.CurrencyId.Length > 0) InventoryStore.AddCurrency(d, r.CurrencyId, r.Currency);
                foreach ((string id, int amount) in r.Ingredients)
                {
                    int got = InventoryStore.AddIngredient(d, id, amount);
                    if (got != 0) added[id] = (added.TryGetValue(id, out int v) ? v : 0) + got;
                }
                return (new Dictionary<string, int>(d.Currencies), added);
            });
            if (r.Currency > 0) InventoryHandler.SendCurrencies(server, connection, wallet);
            if (deltas.Count > 0) InventoryHandler.Send(server, connection, m => InventoryWire.WriteClientUpdateIngredients(m, null, deltas));
        }
        List<string> items = RewardItems(connection, r);
        if (items.Count > 0)
        {
            List<string> leftover = ItemDelivery.Give(server, connection, role, items, "quest " + def.Id);
            if (leftover.Count > 0)
            {
                Accounts.Change(d =>
                {
                    d.Pilot.PendingRewardItems.AddRange(leftover);
                    return 0;
                });
                WorldObjects.SendChat(server, connection, leftover.Count + " reward item(s) are waiting: free a slot in the cargo or the storage.");
            }
        }

        Send(server, connection, m => CraftingWire.WriteQuestCompletion(m, instanceId, r, items));
        PlayerQuests.Send(server, connection, new[] { instanceId });
        log("QUEST", tag + " " + (def.AutoComplete ? "claimed " : "handed in ") + instanceId + ": " + r + (items.Count > 0 ? ", " + string.Join(", ", items) : "") +
            (itemsTaken > 0 ? " (took " + itemsTaken + " quest item(s))" : ""));
    }

    // What a quest pays (quests.json): by its kind.
    private static QuestReward Rewards(QuestDef def, int planeLevel)
    {
        QuestSettings settings = QuestSettingsFile.Current;
        QuestRewardSettings rs = settings.Rewards;
        var r = new QuestReward();
        if (def.Kind == "daily")
        {
            DailyRewardSettings dr = settings.DailyReward;
            r.PilotXp = Math.Max(0, dr.PilotXp);
            r.CurrencyId = dr.CurrencyId;
            r.Currency = Math.Max(0, dr.Currency);
            r.ItemTable = dr.ItemTable;
            r.ItemTier = Math.Clamp(planeLevel / 2, 1, 10);
            return r;
        }

        float worth = 0f;
        foreach (QuestGoalDef goal in def.Goals)
        {
            if (goal.Units.Count == 0) continue;
            worth += goal.Target * ProgressionData.EnemyXp(goal.Units[0], def.Tier, 0f);
        }
        // World bosses, boss bounties and squad bounties: their kills already give a lot of XP (bossPlaneXpFactor).
        bool big = def.Kind == "boss" || def.IsBounty;
        float multiplier = big ? Math.Max(0f, rs.BossMultiplier) : 1f;
        float factor = big ? rs.BossPlaneXpFactor : rs.PlaneXpFactor;
        r.PlaneXp = Math.Max(0, (int)Math.Round(Math.Max(rs.MinimumPlaneXp, worth * factor)));
        r.PilotXp = Math.Max(0, (int)Math.Round(rs.PilotXpPerTier * def.Tier * multiplier));
        r.CurrencyId = rs.CurrencyId;
        r.Currency = Math.Max(0, (int)Math.Round(rs.CurrencyPerTier * def.Tier * multiplier));
        r.ItemTier = def.Tier;
        if (def.IsBounty)
        {
            string baseId = def.Id.EndsWith("_week5", StringComparison.Ordinal) ? def.Id.Substring(0, def.Id.Length - "_week5".Length) : def.Id;
            if (settings.BountyRewards.TryGetValue(def.Id, out List<CraftOutput>? list) || settings.BountyRewards.TryGetValue(baseId, out list))
            {
                foreach (CraftOutput o in list)
                {
                    if (o.Id.Length == 0 || o.Amount <= 0) continue;
                    if (o.Type == "Ingredient") r.Ingredients.Add((o.Id, o.Amount));
                    else if (o.Type == "Currency" && o.Id == r.CurrencyId) r.Currency += o.Amount;
                }
            }
        }
        else
        {
            r.ItemTable = def.IsBossQuest ? rs.BossItemTable : rs.ItemTable;
        }
        return r;
    }

    private static List<string> RewardItems(NetConnection connection, QuestReward r)
    {
        LootTableFile? table = r.ItemTable.Length > 0 ? LootTables.Get(r.ItemTable) : null;
        if (table == null) return new List<string>();
        LootContext ctx = InventoryHandler.BuildLootContext(connection);
        ctx.Place = "quest";
        ctx.Tier = r.ItemTier;
        var drawn = new DrawnLoot();
        LootTables.DrawTable(table, r.ItemTier, ctx, drawn, "quest reward");
        return drawn.Items;
    }

    // ------------------------------------------------------------------ kills and dungeons

    // A unit died and this player gets its credit (Enemies, the same players that get its loot). Counts the kill goals and
    // drops the items of the collect goals. members: the players of the instance (squad bounties count the others nearby).
    public static void EnemyKilled(NetServer server, NetConnection connection, string templateName, float x, float y, double now,
        IReadOnlyList<NetConnection> members)
    {
        QuestSettings settings = QuestSettingsFile.Current;
        if (!settings.QuestsEnabled) return;
        using Accounts.Scope accountScope = Accounts.UseFor(connection);
        long nowTicks = DateTime.UtcNow.Ticks;
        List<(string Key, ActiveQuest Quest)> active = Accounts.Read(d => d.Quests.Active
            .Where(p => p.Value.EndTicks <= 0 || p.Value.EndTicks > nowTicks).Select(p => (p.Key, p.Value)).ToList());
        if (active.Count == 0) return;
        string terrain = DungeonServer.TerrainOf(connection) ?? "";

        bool changed = false;
        var drops = new List<string>();
        int? nearby = null;
        foreach ((string key, ActiveQuest quest) in active)
        {
            QuestDef? def = QuestCatalog.Get(quest.ConfigId);
            if (def == null) continue;
            for (int i = 0; i < def.Goals.Count; i++)
            {
                QuestGoalDef goal = def.Goals[i];
                if (!goal.Units.Any(u => string.Equals(u, templateName, StringComparison.OrdinalIgnoreCase))) continue;
                if (goal.Dungeon.Length > 0 && !string.Equals(goal.Dungeon, terrain, StringComparison.OrdinalIgnoreCase)) continue;
                if (goal.Type == "kill" || goal.Type == "encounter")
                {
                    if (goal.NearbyPlayers > 0)
                    {
                        int needed = settings.SquadPlayersOverride >= 0 ? settings.SquadPlayersOverride : goal.NearbyPlayers;
                        nearby ??= OthersNearby(connection, members, x, y, settings.SquadNearbyRadius);
                        if (nearby.Value < needed)
                        {
                            log("QUEST", "kill of " + templateName + " does not count for " + key + ": " + nearby.Value + " other player(s) near, " + needed + " needed");
                            continue;
                        }
                    }
                    if (AddProgress(key, def, i, 1f))
                    {
                        changed = true;
                        log("QUEST", "kill of " + templateName + " counts for " + key);
                    }
                }
                else if (goal.Type == "collect")
                {
                    int owned = InventoryStore.Read(d => d.SharedCargo.Concat(d.Storage.Cargo).Concat(d.Planes.Values.SelectMany(p => p.Cargo))
                        .Count(it => it != null && goal.Items.Contains(it.DefId)));
                    if (owned + drops.Count(id => goal.Items.Contains(id)) >= goal.Target) continue;
                    if (Random.Shared.NextDouble() < goal.DropChance * Math.Max(0f, settings.CollectDropChanceMultiplier))
                        drops.Add(goal.Items[0]);
                }
            }
        }

        for (int i = 0; i < drops.Count; i++)
        {
            float bx = x + (float)Math.Cos(i * 2.1) * 0.9f;
            float by = y + (float)Math.Sin(i * 2.1) * 0.9f;
            LootDrops.SpawnBag(server, connection, InventoryStore.NewItem(drops[i]), bx, by, now, "quest " + templateName);
        }
        if (drops.Count > 0) log("QUEST", templateName + " dropped quest item(s) " + string.Join(", ", drops));
        // The tutorial missions complete themselves (they have no giver). TryComplete sends the quest list when one finishes.
        bool finishedMission = FirstMission.TryComplete(server, connection) || TutorialCampaign.TryComplete(server, connection);
        if (changed && !finishedMission) PlayerQuests.Send(server, connection, null);
    }

    // A dungeon of this player was finished (DungeonServer.MarkFinished): encounter and questComplete goals of that dungeon are done.
    public static void DungeonFinished(NetConnection connection, string terrain)
    {
        if (!QuestSettingsFile.Current.QuestsEnabled || connection.Peer is not NetServer server) return;
        using Accounts.Scope accountScope = Accounts.UseFor(connection);
        long nowTicks = DateTime.UtcNow.Ticks;
        List<(string Key, ActiveQuest Quest)> active = Accounts.Read(d => d.Quests.Active
            .Where(p => p.Value.EndTicks <= 0 || p.Value.EndTicks > nowTicks).Select(p => (p.Key, p.Value)).ToList());
        bool changed = false;
        foreach ((string key, ActiveQuest quest) in active)
        {
            QuestDef? def = QuestCatalog.Get(quest.ConfigId);
            if (def == null) continue;
            for (int i = 0; i < def.Goals.Count; i++)
            {
                QuestGoalDef goal = def.Goals[i];
                if ((goal.Type != "questcomplete" && goal.Type != "encounter") ||
                    !string.Equals(goal.FinishDungeon, terrain, StringComparison.OrdinalIgnoreCase)) continue;
                if (AddProgress(key, def, i, goal.Target))
                {
                    changed = true;
                    log("QUEST", terrain + " finished: goal " + (i + 1) + " of " + key + " done");
                }
            }
        }
        if (changed) PlayerQuests.Send(server, connection, null);
    }

    // The units the quest pointer of the open world shows for this quest (WorldServer.Guidance.cs): the units of its kill and collect
    // goals that are not done yet and count outside a dungeon. Null when the quest is not one this player has taken (or it ended).
    public static HashSet<string>? GuidanceUnits(NetConnection connection, string instanceId)
    {
        if (!QuestSettingsFile.Current.QuestsEnabled) return null;
        using Accounts.Scope accountScope = Accounts.UseFor(connection);
        long nowTicks = DateTime.UtcNow.Ticks;
        ActiveQuest? quest = Accounts.Read(d => d.Quests.Active.TryGetValue(instanceId, out ActiveQuest? a) ? a : null);
        if (quest == null || (quest.EndTicks > 0 && quest.EndTicks <= nowTicks)) return null;
        QuestDef? def = QuestCatalog.Get(quest.ConfigId);
        if (def == null) return null;
        var units = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < def.Goals.Count; i++)
        {
            QuestGoalDef goal = def.Goals[i];
            if (goal.Dungeon.Length > 0) continue;
            if (goal.Type == "kill")
            {
                float progress = i < quest.Progress.Count ? quest.Progress[i] : 0f;
                if (progress >= goal.Target) continue;
            }
            else if (goal.Type == "collect")
            {
                int owned = InventoryStore.Read(d => d.SharedCargo.Concat(d.Storage.Cargo).Concat(d.Planes.Values.SelectMany(p => p.Cargo))
                    .Count(it => it != null && goal.Items.Contains(it.DefId)));
                if (owned >= goal.Target) continue;
            }
            else continue;
            units.UnionWith(goal.Units);
        }
        return units;
    }

    private static bool AddProgress(string key, QuestDef def, int goalIndex, float amount)
    {
        QuestGoalDef goal = def.Goals[goalIndex];
        return Accounts.Change(d =>
        {
            if (!d.Quests.Active.TryGetValue(key, out ActiveQuest? a)) return false;
            while (a.Progress.Count < def.Goals.Count) a.Progress.Add(0f);
            if (a.Progress[goalIndex] >= goal.Target) return false;
            a.Progress[goalIndex] = Math.Min(goal.Target, a.Progress[goalIndex] + amount);
            return true;
        });
    }

    // Other players of the instance with a live plane within the radius of (x, y).
    private static int OthersNearby(NetConnection connection, IReadOnlyList<NetConnection> members, float x, float y, float radius)
    {
        int count = 0;
        foreach (NetConnection other in members)
        {
            if (ReferenceEquals(other, connection)) continue;
            if (!Game.GetPlane(other.RemoteUniqueIdentifier, out float ox, out float oy, out bool alive, out _) || !alive) continue;
            float dx = ox - x, dy = oy - y;
            if (dx * dx + dy * dy <= radius * radius) count++;
        }
        return count;
    }

    private static string Describe(QuestGoalDef g) => g.Type switch
    {
        "kill" => "kill " + g.Target + " " + string.Join("|", g.Units) + (g.Dungeon.Length > 0 ? " in " + g.Dungeon : "") +
                  (g.NearbyPlayers > 0 ? " with " + g.NearbyPlayers + " other player(s) near" : ""),
        "collect" => "collect " + g.Target + " " + string.Join("|", g.Items) + " from " + string.Join("|", g.Units),
        _ => g.Type + " " + (g.FinishDungeon.Length > 0 ? "finish " + g.FinishDungeon : string.Join("|", g.Units))
    };

    private static void Send(NetServer server, NetConnection? connection, Action<NetOutgoingMessage> write)
    {
        if (connection == null || connection.Status != NetConnectionStatus.Connected) return;
        NetOutgoingMessage message = server.CreateMessage();
        write(message);
        server.SendMessage(message, connection, NetDeliveryMethod.ReliableOrdered, 0);
    }
}
