using Lidgren.Network;

public static partial class CombatSimServer
{
    public static CombatSimBuilds.SimPlane? PendingPlane(string accountId)
    {
        lock (gate)
        {
            return pending.TryGetValue(accountId, out Pending? join) ? join.Plane : null;
        }
    }

    private static void SpawnWave(Room room, double now, Action<string, string> log)
    {
        try
        {
            SpawnWaveBody(room, now, log);
        }
        finally
        {
            lock (gate) room.Spawning = false;
        }
    }

    private static void SpawnWaveBody(Room room, double now, Action<string, string> log)
    {
        Pilot? sample;
        lock (gate)
        {
            EnsurePrimary(room);
            sample = null;
            if (room.Primary != null)
            {
                foreach (Pilot pilot in room.Pilots)
                {
                    if (ReferenceEquals(pilot.Connection, room.Primary))
                    {
                        sample = pilot;
                        break;
                    }
                }
            }
        }
        if (sample == null || room.Primary == null) return;
        IReadOnlyList<CombatSimSettings.WaveDef> waves = CombatSimSettings.Waves(sample.Join.Variant.Id);
        if (waves.Count == 0)
        {
            foreach (Pilot pilot in room.Pilots.ToList())
            {
                if (pilot.ReturnAt < 0) Finish(pilot, now, log, "no waves in combatsim.json");
            }
            room.Closed = true;
            return;
        }
        bool survival = CombatSimSettings.Survival(sample.Join.Variant.Id);
        if (!survival && room.WaveIndex >= waves.Count)
        {
            foreach (Pilot pilot in room.Pilots.ToList())
            {
                if (pilot.ReturnAt < 0) Finish(pilot, now, log, "cleared the last wave");
            }
            room.Closed = true;
            return;
        }
        int index = survival ? room.WaveIndex % waves.Count : room.WaveIndex;
        CombatSimSettings.WaveDef wave = waves[index];
        if (wave.DamageBuff.Length > 0 && ProgressionData.Buffs.ContainsKey(wave.DamageBuff))
        {
            foreach (Pilot pilot in room.Pilots)
            {
                if (!pilot.Spawned || pilot.Finished) continue;
                SendBuff(pilot.Server, pilot.Connection, wave.DamageBuff, pilot.Join.Plane.CharacterId);
            }
        }

        int total = 0;
        foreach (CombatSimSettings.UnitLine line in wave.Units) total += Math.Max(1, line.Count);
        if (total < 1) total = 1;
        int placed = 0;
        room.WaveUnits.Clear();
        foreach (CombatSimSettings.UnitLine line in wave.Units)
        {
            if (line.Template.Length == 0) continue;
            for (int i = 0; i < line.Count; i++)
            {
                float angle = (placed + 1) * (360f / total) * (MathF.PI / 180f);
                float radius = 18f + (room.WaveIndex % 3) * 3f;
                float x = room.SpawnX + MathF.Sin(angle) * radius;
                float y = room.SpawnY + MathF.Cos(angle) * radius;
                int id = Enemies.SpawnTemplate(sample.Server, room.Primary, Role, line.Template, x, y, true, line.Boss, now, log);
                if (id != 0) room.WaveUnits.Add(id);
                placed++;
            }
        }
        room.WaveLive = room.WaveUnits.Count > 0;
        room.NextWaveAt = room.WaveLive ? -1 : now + 0.5;
        if (!room.WaveLive) room.WaveIndex++;
        string label = wave.Name.Length > 0 ? wave.Name : "Wave " + (room.WaveIndex + 1);
        foreach (Pilot pilot in room.Pilots)
        {
            if (pilot.Connection.Status != NetConnectionStatus.Connected) continue;
            WorldObjects.SendChat(pilot.Server, pilot.Connection, label + (wave.DamageBuff.Length > 0 ? " (" + wave.DamageBuff + ")" : ""));
        }
        log("COMBATSIM", "room " + room.Id + " " + label + ": " + room.WaveUnits.Count + " unit(s)");
        if (!room.WaveLive)
            room.NextWaveAt = now + 1;
    }

    private static void SpawnScenery(Pilot pilot, double now, Action<string, string> log)
    {
        try
        {
            DungeonMapData.Loaded data = DungeonMapData.Get(pilot.Room.MapId, 1f, log);
            foreach (DungeonMapData.EncounterDef encounter in data.Encounters)
            {
                foreach (DungeonMapData.PlacedUnits placed in encounter.Enemies ?? new List<DungeonMapData.PlacedUnits>())
                {
                    if (!data.Types.ContainsKey(placed.Type)) continue;
                    string key = data.Key(placed.Type);
                    foreach (DungeonMapData.PosDef pos in placed.Pos ?? new List<DungeonMapData.PosDef>())
                    {
                        Ground.ToWorld(pos.U / Ground.CellSize, pos.V / Ground.CellSize, out float x, out float y);
                        Enemies.CreateFromScript(pilot.Server, pilot.Connection, Role, key, x, y, pos.Rot, "scenery", null, true, now, log);
                    }
                }
            }
        }
        catch (Exception e)
        {
            log("COMBATSIM", "arena units were not placed: " + e.Message);
        }
    }

    private static void Leaderboard(NetServer server, NetIncomingMessage msg, Action<string, string> log)
    {
        string modeId = msg.ReadString() ?? "";
        int period = msg.ReadInt32();
        int seed = msg.ReadInt32();
        int start = msg.ReadInt32();
        CombatSimCatalog.Mode? mode = CombatSimCatalog.GetMode(modeId);
        CombatSimCatalog.Variant? variant = mode == null ? null : CombatSimCatalog.VariantFor(mode, period);
        IReadOnlyList<CombatSimCatalog.SortKey> sorting = variant?.Sorting ?? new List<CombatSimCatalog.SortKey>();
        string racer = Accounts.AccountIdText;
        if (variant != null && variant.Guild && SocialHandler.DefaultFlock(Accounts.Current, out byte[]? flock, out _))
            racer = PlayerData.ToBase64Url(flock!);
        (List<CombatSimBoard.Row> page, CombatSimBoard.Rank rank) = mode == null
            ? (new List<CombatSimBoard.Row>(), new CombatSimBoard.Rank())
            : CombatSimBoard.Page(mode.Id, mode.Version, period, seed, racer, start, CombatSimCatalog.PageSize, sorting);
        var message = server.CreateMessage();
        CombatSimWire.WriteLeaderboard(message, modeId, period, seed, start, page, rank);
        server.SendMessage(message, msg.SenderConnection, NetDeliveryMethod.ReliableOrdered, 0);
        log("COMBATSIM", Accounts.Current.Name + " leaderboard " + modeId + " period " + period + " from " + start + ": " + page.Count + " row(s)");
    }

    private static void Vague(NetServer server, NetIncomingMessage msg)
    {
        string variantId = msg.ReadString() ?? "";
        CombatSimCatalog.Variant? variant = CombatSimCatalog.GetVariant(variantId);
        CombatSimSettings.RewardRule rewards = CombatSimSettings.RewardsFor(variant?.Guild == true);
        var message = server.CreateMessage();
        CombatSimWire.WriteVague(message, variantId, variant?.Guild == true, rewards);
        server.SendMessage(message, msg.SenderConnection, NetDeliveryMethod.ReliableOrdered, 0);
    }

    private static void PostPeriod(NetServer server, NetConnection connection, Action<string, string> log)
    {
        string accountKey = Accounts.AccountIdText;
        string flockKey = "";
        if (SocialHandler.DefaultFlock(Accounts.Current, out byte[]? flockBytes, out _))
            flockKey = PlayerData.ToBase64Url(flockBytes!);
        DateTime utc = DateTime.UtcNow;
        var claimed = Accounts.Read(d => new HashSet<string>(d.CombatSimClaims ?? new List<string>(), StringComparer.Ordinal));
        foreach (string racer in new[] { accountKey, flockKey })
        {
            if (racer.Length == 0) continue;
            foreach (CombatSimBoard.Row row in CombatSimBoard.RowsOf(racer))
            {
                CombatSimCatalog.Mode? mode = CombatSimCatalog.GetMode(row.Mode);
                if (mode == null) continue;
                if (row.Period == CombatSimCatalog.CurrentPeriodUnix(mode, utc)) continue;
                DateTime end = CombatSimCatalog.PeriodEnd(mode, row.Period);
                if (utc < end || utc > end + mode.ClaimWindow) continue;
                string claimKey = row.Mode + "_" + row.Version + "_" + row.Period + "_" + row.Seed;
                if (!claimed.Add(claimKey)) continue;
                CombatSimCatalog.Variant? variant = CombatSimCatalog.VariantFor(mode, row.Period);
                IReadOnlyList<CombatSimCatalog.SortKey> sorting = variant?.Sorting ?? new List<CombatSimCatalog.SortKey>();
                int place = CombatSimBoard.Place(row, sorting, out int total);
                if (place <= 0) continue;
                bool flock = variant?.Guild == true;
                CombatSimSettings.RewardRule rewards = CombatSimSettings.RewardsFor(flock);
                if (rewards.PeriodGold > 0)
                    InventoryStore.Change(d => { InventoryStore.AddCurrency(d, "gold", rewards.PeriodGold); return 0; });
                if (rewards.PeriodIngredient > 0 && rewards.Ingredient.Length > 0)
                    InventoryStore.Change(d => InventoryStore.AddIngredient(d, rewards.Ingredient, rewards.PeriodIngredient));
                string trail = "";
                if (place == 1 && rewards.Trail.Length > 0)
                {
                    List<string> left = ItemDelivery.Give(server, connection, "nexus", new[] { rewards.Trail }, "combat sim period reward");
                    if (left.Count == 0) trail = rewards.Trail;
                }
                Dictionary<string, int> currencies = InventoryStore.Read(d => new Dictionary<string, int>(d.Currencies));
                InventoryHandler.SendCurrencies(server, connection, currencies);
                var claim = new CombatSimBoard.Claim
                {
                    Mode = row.Mode,
                    Version = row.Version,
                    Period = row.Period,
                    Seed = row.Seed,
                    Rank = place,
                    Percentile = total <= 0 ? 0f : place / (float)total,
                    ProgressA = row.Value0,
                    ProgressB = row.Value1,
                    ProgressC = row.Value2,
                    Xp = (int)row.Value3,
                    TimePlayed = row.Value4,
                    PilotRank = (int)row.Value5,
                    PlaneClass = row.PlaneClass
                };
                var message = server.CreateMessage();
                CombatSimWire.WritePostPeriod(message, claim, rewards.PeriodGold, "gold", rewards.PeriodIngredient, rewards.Ingredient, trail);
                server.SendMessage(message, connection, NetDeliveryMethod.ReliableOrdered, 0);
                Accounts.Change(d =>
                {
                    d.CombatSimClaims ??= new List<string>();
                    if (!d.CombatSimClaims.Contains(claimKey)) d.CombatSimClaims.Add(claimKey);
                    return 0;
                });
                log("COMBATSIM", Accounts.Current.Name + " claimed " + row.Mode + " period " + row.Period + " rank " + place + "/" + total +
                    (trail.Length > 0 ? " and " + trail : ""));
            }
        }
    }
}
