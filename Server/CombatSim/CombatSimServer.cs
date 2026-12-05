using Lidgren.Network;

// Combat Sim server (ServerRole.CombatSim = 4, its own UDP port).
// The Nexus handles 602: requirements, the day's variant, the same plane the menu rolled, attempts and gold.
// This server then runs that temporary plane on the arena map. The plane is not added to the hangar, and its
// XP and items are not written to the account. Death or the last wave sends 601 and, a few seconds later,
// switches back to the Nexus with the plane the player docked in.

public static partial class CombatSimServer
{
    public const string Role = "combatsim";
    public const string ProcId = "revive-combatsim-1";
    public const string DefaultMapId = "combat_sim";
    public const string CatalogTerrain = "DungeonCombatsim";
    public const double ResultSeconds = 8;

    public static Action<NetServer, NetConnection, string>? ReturnToNexus;

    private static readonly object gate = new object();
    private static readonly Dictionary<string, Pending> pending = new Dictionary<string, Pending>(StringComparer.Ordinal);
    private static readonly Dictionary<string, Room> rooms = new Dictionary<string, Room>(StringComparer.Ordinal);
    private static readonly Dictionary<NetConnection, Pilot> pilots = new Dictionary<NetConnection, Pilot>();
    private static int nextRoom;
    private static int nextAudit = 700000;

    private sealed class Pending
    {
        public string AccountId = "";
        public string HangarCharacterId = "";
        public string PlayerName = "";
        public int PilotRank = 1;
        public CombatSimCatalog.Mode Mode = null!;
        public CombatSimCatalog.Variant Variant = null!;
        public int Period;
        public int Seed;
        public CombatSimBuilds.SimPlane Plane = null!;
        public string FlockId = "";
        public string FlockName = "";
        public byte[]? FlockBytes;
        public string RacerKey = "";
        public byte[] RacerBytes = new byte[16];
        public string RacerName = "";
    }

    private sealed class Room
    {
        public string Id = "";
        public string Key = "";
        public double OpenedAt;
        public double StartAt = -1;
        public bool Scenery;
        public int WaveIndex = -1;
        public double NextWaveAt = -1;
        public bool WaveLive;
        public bool Spawning;
        public readonly List<int> WaveUnits = new List<int>();
        public string MapId = DefaultMapId;
        public Maps.Map? Map;
        public float SpawnX;
        public float SpawnY;
        public NetConnection? Primary;
        public readonly List<Pilot> Pilots = new List<Pilot>();
        public bool Closed;
    }

    private sealed class Pilot
    {
        public Pending Join = null!;
        public Room Room = null!;
        public NetServer Server = null!;
        public NetConnection Connection = null!;
        public double SpawnedAt = -1;
        public bool Spawned;
        public bool Finished;
        public double ReturnAt = -1;
        public int WavesCleared;
        public bool BuffSent;
    }

    public static void Start(Action<string, string> log)
    {
        CombatSimSettings.Start(log);
        CombatSimCatalog.EnsureLoaded();
        CombatSimBoard.Load(log);
        DateTime utc = DateTime.UtcNow;
        foreach (string id in new[] { "daily_solo", "daily_guild" })
        {
            CombatSimCatalog.Mode? mode = CombatSimCatalog.GetMode(id);
            if (mode == null)
            {
                log("COMBATSIM", id + " was not in combatSimulations");
                continue;
            }
            int period = CombatSimCatalog.CurrentPeriodUnix(mode, utc);
            CombatSimCatalog.Variant? variant = CombatSimCatalog.VariantFor(mode, period);
            log("COMBATSIM", id + " period " + period + " (" + CombatSimCatalog.FromUnix(period).ToString("yyyy-MM-dd HH:mm") + " UTC): " +
                (variant == null ? "no variant" : variant.Id + " on " + variant.Terrain));
        }
    }

    public static bool Handles(ushort id) => CombatSimWire.Handles(id);

    public static void Handle(NetServer server, NetIncomingMessage msg, ushort id, string role, double now, Action<string, string> log)
    {
        switch (id)
        {
            case CombatSimWire.MsgStartAndJoin:
                Join(server, msg, role, log);
                break;
            case CombatSimWire.MsgRequestLeaderboard:
                Leaderboard(server, msg, log);
                break;
            case CombatSimWire.MsgRequestPostPeriod:
                PostPeriod(server, msg.SenderConnection, log);
                break;
            case CombatSimWire.MsgRequestVague:
                Vague(server, msg);
                break;
        }
    }

    // Called on the Combat Sim port, before the welcome. Null: this account did not ask to join.
    public static string? PrepareSession(NetServer server, NetConnection connection, string accountId, double now, Action<string, string> log)
    {
        lock (gate)
        {
            if (!pending.Remove(accountId, out Pending? join))
            {
                log("COMBATSIM", accountId + " connected to the Combat Sim port without a join");
                return null;
            }
            Room room = RoomFor(join, now, log);
            var pilot = new Pilot { Join = join, Room = room, Server = server, Connection = connection };
            room.Pilots.Add(pilot);
            pilots[connection] = pilot;
            if (room.Primary == null || room.Primary.Status != NetConnectionStatus.Connected)
                room.Primary = connection;
            if (join.Variant.GroupSize > 1 && room.Pilots.Count >= join.Variant.GroupSize)
                room.StartAt = Math.Min(room.StartAt < 0 ? double.MaxValue : room.StartAt, now + CombatSimCatalog.StartGraceSeconds);
            log("COMBATSIM", join.PlayerName + " -> " + join.Variant.Id + " room " + room.Id + " (" + room.Pilots.Count + "/" + join.Variant.GroupSize + ")");
            if (join.Variant.Guild && room.Pilots.Count == 1)
                NoticeFlock(join, log);
            return join.Variant.Terrain;
        }
    }

    public static CombatSimBuilds.SimPlane? WelcomePlane(NetConnection connection)
    {
        lock (gate)
        {
            return pilots.TryGetValue(connection, out Pilot? pilot) ? pilot.Join.Plane : null;
        }
    }

    public static string? HangarCharacter(NetConnection connection)
    {
        lock (gate)
        {
            return pilots.TryGetValue(connection, out Pilot? pilot) ? pilot.Join.HangarCharacterId : null;
        }
    }

    public static CombatSimBuilds.SimPlane? LivePlane(NetConnection connection) => WelcomePlane(connection);

    public static string RoomKey(NetConnection connection)
    {
        lock (gate)
        {
            return pilots.TryGetValue(connection, out Pilot? pilot) ? "combatsim:" + pilot.Room.Id : "";
        }
    }

    public static void SpawnPoint(NetConnection connection, out float x, out float y, out float rotation)
    {
        x = 0f;
        y = 0f;
        rotation = 0f;
        lock (gate)
        {
            if (!pilots.TryGetValue(connection, out Pilot? pilot) || pilot.Room.Map == null) return;
            pilot.Room.Map.Spawn.World(out x, out y);
            rotation = pilot.Room.Map.HasSpawn ? pilot.Room.Map.Spawn.Rotation : 0f;
        }
    }

    public static void PlayerJoined(NetServer server, NetConnection connection, double now, Action<string, string> log)
    {
        Pilot? pilot;
        lock (gate) pilots.TryGetValue(connection, out pilot);
        if (pilot == null) return;

        if (pilot.Room.Primary != null && !ReferenceEquals(pilot.Room.Primary, connection))
            Enemies.AddMember(server, pilot.Room.Primary, connection, Role, now);

        Maps.Map? map = pilot.Room.Map;
        if (map == null)
        {
            log("COMBATSIM", "no arena map for " + pilot.Join.PlayerName);
            return;
        }
        NetOutgoingMessage floor = server.CreateMessage();
        map.WriteFloor(floor, map.CreatePlan(), out string summary);
        server.SendMessage(floor, connection, NetDeliveryMethod.ReliableOrdered, 0);
        log("FLOOR", "[combatsim] ClientReceiveTerrainTiles sent (" + floor.LengthBytes + " bytes, " + map.Name + ": " + summary + ")");
    }

    public static void PlaneSpawned(NetServer server, NetConnection connection, double now, Action<string, string> log)
    {
        Pilot? pilot;
        lock (gate)
        {
            if (!pilots.TryGetValue(connection, out pilot) || pilot.Spawned) return;
            pilot.Spawned = true;
            pilot.SpawnedAt = now;
            if (pilot.Join.Variant.GroupSize <= 1)
                pilot.Room.StartAt = now + 1;
            else if (pilot.Room.Pilots.Count >= pilot.Join.Variant.GroupSize)
                pilot.Room.StartAt = Math.Min(pilot.Room.StartAt < 0 ? double.MaxValue : pilot.Room.StartAt, now + CombatSimCatalog.StartGraceSeconds);
        }
        if (pilot == null) return;

        if (!pilot.BuffSent && pilot.Join.Variant.BuffId.Length > 0 && ProgressionData.Buffs.ContainsKey(pilot.Join.Variant.BuffId))
        {
            pilot.BuffSent = true;
            SendBuff(server, connection, pilot.Join.Variant.BuffId, pilot.Join.Plane.CharacterId);
            log("COMBATSIM", pilot.Join.PlayerName + ": buff " + pilot.Join.Variant.BuffId + " (session only, x" +
                pilot.Join.Variant.XpMultiplier.ToString("0.##") + " plane XP)");
        }

        bool scenery = false;
        bool sendExisting = false;
        lock (gate)
        {
            if (!pilot.Room.Scenery && ReferenceEquals(pilot.Room.Primary, connection))
            {
                pilot.Room.Scenery = true;
                scenery = true;
            }
            sendExisting = pilot.Room.Primary != null && !ReferenceEquals(pilot.Room.Primary, connection);
        }
        if (scenery) SpawnScenery(pilot, now, log);
        if (sendExisting) Enemies.SendStateTo(connection, now);
    }

    public static void Update(NetServer server, double now, Action<string, string> log)
    {
        List<Pilot> due;
        List<Room> spawn = new List<Room>();
        lock (gate)
        {
            foreach (Room room in rooms.Values)
            {
                if (room.Closed) continue;
                EnsurePrimary(room);
                if (room.Primary == null) continue;
                if (room.StartAt < 0 || now < room.StartAt) continue;
                if (room.WaveIndex < 0 && !room.WaveLive)
                {
                    room.WaveIndex = 0;
                    room.NextWaveAt = now;
                }
                if (room.WaveLive)
                {
                    int[] ids = room.WaveUnits.ToArray();
                    NetConnection primary = room.Primary;
                    // Count outside this lock: Enemies takes Game.Lock, and a Nexus join holds that lock then this one.
                    Monitor.Exit(gate);
                    int alive;
                    try { alive = Enemies.CountAlive(primary, ids); }
                    finally { Monitor.Enter(gate); }
                    if (alive > 0) continue;
                    room.WaveLive = false;
                    room.WaveUnits.Clear();
                    foreach (Pilot member in room.Pilots)
                    {
                        if (member.ReturnAt < 0) member.WavesCleared = room.WaveIndex + 1;
                    }
                    ApplyClimb(room);
                    bool survival = CombatSimSettings.Survival(room.Pilots[0].Join.Variant.Id);
                    IReadOnlyList<CombatSimSettings.WaveDef> waves = CombatSimSettings.Waves(room.Pilots[0].Join.Variant.Id);
                    bool last = !survival && waves.Count > 0 && room.WaveIndex >= waves.Count - 1;
                    if (last)
                    {
                        foreach (Pilot member in room.Pilots.ToList())
                        {
                            if (member.ReturnAt < 0) Finish(member, now, log, "cleared the last wave");
                        }
                        room.Closed = true;
                        continue;
                    }
                    room.WaveIndex++;
                    room.NextWaveAt = now + 2;
                }
                if (!room.WaveLive && room.NextWaveAt >= 0 && now >= room.NextWaveAt && !room.Spawning)
                {
                    room.Spawning = true;
                    spawn.Add(room);
                }
            }

            due = pilots.Values.Where(p => !p.Finished && p.ReturnAt >= 0 && now >= p.ReturnAt && p.Server == server).ToList();
            foreach (Pilot pilot in due) pilot.Finished = true;
        }
        foreach (Room room in spawn)
            SpawnWave(room, now, log);
        foreach (Pilot pilot in due)
        {
            if (pilot.Connection.Status != NetConnectionStatus.Connected) continue;
            ReturnToNexus?.Invoke(pilot.Server, pilot.Connection, "[combatsim] result shown, back to the Nexus");
        }
    }

    public static void PlaneDown(NetServer server, NetConnection connection, double now, Action<string, string> log)
    {
        lock (gate)
        {
            if (!pilots.TryGetValue(connection, out Pilot? pilot) || pilot.Finished || pilot.ReturnAt >= 0) return;
            Finish(pilot, now, log, "plane destroyed");
        }
    }

    public static bool IsSimRole(string role) =>
        role.Trim('[', ']').Equals(Role, StringComparison.OrdinalIgnoreCase);

    // The first player to arrive owns the enemy instance. When they leave, the next pilot who is still
    // fighting takes that role. Enemies.Disconnected already keeps the instance for the remaining members.
    public static void Disconnected(NetConnection? connection)
    {
        if (connection == null) return;
        lock (gate)
        {
            if (!pilots.TryGetValue(connection, out Pilot? pilot)) return;
            pilots.Remove(connection);
            Room room = pilot.Room;
            room.Pilots.Remove(pilot);
            EnsurePrimary(room);
            if (room.Pilots.Count == 0) room.Closed = true;
        }
    }

    // Primary stays the connection the wave code asks Enemies about. A pilot already heading back to the
    // Nexus is not it: the people still in the fight are.
    private static void EnsurePrimary(Room room)
    {
        if (room.Primary != null && room.Primary.Status == NetConnectionStatus.Connected &&
            pilots.TryGetValue(room.Primary, out Pilot? current) && current.Room == room && current.ReturnAt < 0)
            return;
        room.Primary = null;
        foreach (Pilot pilot in room.Pilots)
        {
            if (pilot.ReturnAt >= 0 || pilot.Finished) continue;
            if (pilot.Connection.Status != NetConnectionStatus.Connected) continue;
            room.Primary = pilot.Connection;
            return;
        }
    }

    // Kill XP stays on the temporary plane. Returns false from EnemyKilled so the account gets no XP and no loot.
    public static void OnKillXp(NetServer server, NetConnection connection, string template, int tier, float maxHp)
    {
        Pilot? pilot;
        lock (gate)
        {
            if (!pilots.TryGetValue(connection, out pilot) || pilot.Finished) return;
            float raw = ProgressionData.EnemyXp(template, tier, maxHp) * Math.Max(0f, ProgressionSettingsFile.Current.PlaneXpMultiplier) * pilot.Join.Variant.XpMultiplier;
            int gained = ProgressionData.RoundToInt(raw);
            if (gained <= 0) return;
            pilot.Join.Plane.Xp += gained;
            int level = ProgressionData.PlaneLevels.LevelFromXp(pilot.Join.Plane.Xp);
            if (level < 1) level = 1;
            pilot.Join.Plane.Level = level;
        }
        if (pilot == null) return;
        TellXp(server, connection, pilot);
    }

    private static void Join(NetServer server, NetIncomingMessage msg, string role, Action<string, string> log)
    {
        string modeId = msg.ReadString() ?? "";
        int period = msg.ReadInt32();
        int seed = msg.ReadInt32();
        int choice = msg.ReadInt32();
        NetConnection connection = msg.SenderConnection;

        if (!role.Equals("nexus", StringComparison.OrdinalIgnoreCase))
        {
            Fail(server, connection, "Combat Sim is joined from the Nexus.");
            return;
        }

        CombatSimCatalog.Mode? mode = CombatSimCatalog.GetMode(modeId);
        if (mode == null)
        {
            Fail(server, connection, "Unknown Combat Sim mode.");
            return;
        }
        int current = CombatSimCatalog.CurrentPeriodUnix(mode, DateTime.UtcNow);
        if (period != current)
        {
            Fail(server, connection, "That period is not the current one.");
            return;
        }
        CombatSimCatalog.Variant? variant = CombatSimCatalog.VariantFor(mode, period);
        if (variant == null)
        {
            Fail(server, connection, "This mode has no variant today.");
            return;
        }

        bool admin = PlayerSessions.Of(connection)?.FromThisPc == true;
        bool inFlock = SocialHandler.DefaultFlock(Accounts.Current, out byte[]? flockBytes, out string flockName);
        string flockId = flockBytes != null ? PlayerData.ToBase64Url(flockBytes) : "";
        var check = new CombatSimCatalog.PlayerCheck
        {
            PilotLevel = Accounts.Pilot().Level,
            IsAdmin = admin,
            InGuild = inFlock
        };
        if (!CombatSimCatalog.RequirementsPass(variant, check, true, out string why))
        {
            Fail(server, connection, why);
            return;
        }

        List<CombatSimBuilds.Build> builds = CombatSimBuilds.List(mode, variant, period, seed);
        if (choice < 0 || choice >= builds.Count)
        {
            Fail(server, connection, "That plane is not in today's list.");
            return;
        }
        CombatSimBuilds.SimPlane? plane = CombatSimBuilds.Create(mode, period, seed, builds[choice], Accounts.AccountId);
        if (plane == null)
        {
            Fail(server, connection, "That plane could not be built.");
            return;
        }

        string hangar = Game.GetPlaneCharacterId(connection) ?? "";
        if (hangar.Length == 0)
            hangar = Accounts.Planes().FirstOrDefault()?.CharacterId ?? "";
        if (hangar.Length == 0)
        {
            Fail(server, connection, "You need a plane in the hangar to return to.");
            return;
        }

        string attemptKey = CombatSimCatalog.AttemptKey(mode, variant, period, flockId);
        int used = Accounts.Read(d =>
        {
            d.CombatSimAttempts ??= new Dictionary<string, int>(StringComparer.Ordinal);
            return d.CombatSimAttempts.TryGetValue(attemptKey, out int n) ? n : 0;
        });
        if (variant.AttemptsFree >= 0 && used >= variant.AttemptsFree)
        {
            if (variant.PriceAmount <= 0 || variant.PriceCurrency.Length == 0)
            {
                Fail(server, connection, "No attempts left.");
                return;
            }
            bool paid = false;
            InventoryStore.Change(d =>
            {
                if (InventoryStore.Currency(d, variant.PriceCurrency) < variant.PriceAmount) return 0;
                InventoryStore.AddCurrency(d, variant.PriceCurrency, -variant.PriceAmount);
                paid = true;
                return 1;
            });
            if (!paid)
            {
                Fail(server, connection, "Not enough " + variant.PriceCurrency + " (" + variant.PriceAmount + ").");
                return;
            }
            Dictionary<string, int> currencies = InventoryStore.Read(d => new Dictionary<string, int>(d.Currencies));
            InventoryHandler.SendCurrencies(server, connection, currencies);
            log("COMBATSIM", Accounts.Current.Name + " paid " + variant.PriceAmount + " " + variant.PriceCurrency + " for another attempt");
        }

        Accounts.Change(d =>
        {
            d.CombatSimAttempts ??= new Dictionary<string, int>(StringComparer.Ordinal);
            d.CombatSimAttempts.TryGetValue(attemptKey, out int n);
            d.CombatSimAttempts[attemptKey] = n + 1;
            return n + 1;
        });

        bool guild = variant.Guild;
        var entry = new Pending
        {
            AccountId = Accounts.AccountIdText,
            HangarCharacterId = hangar,
            PlayerName = Accounts.Current.Name,
            PilotRank = Accounts.Pilot().Level,
            Mode = mode,
            Variant = variant,
            Period = period,
            Seed = seed,
            Plane = plane,
            FlockId = flockId,
            FlockName = flockName ?? "",
            FlockBytes = flockBytes,
            RacerKey = guild ? flockId : Accounts.AccountIdText,
            RacerBytes = guild && flockBytes != null ? flockBytes : Accounts.AccountId,
            RacerName = guild ? (flockName ?? "") : Accounts.Current.Name
        };
        lock (gate) pending[entry.AccountId] = entry;
        log("COMBATSIM", entry.PlayerName + " joined " + mode.Id + " / " + variant.Id + " as " + plane.PlaneClass + "/" + plane.Variant +
            " level " + plane.Level + " (choice " + choice + " of " + builds.Count + ", attempt " + (used + 1) + ")");
        ProgramSwitch?.Invoke(server, connection, entry.Variant.Terrain);
    }

    // Set by Program so this file does not take a dependency on the switch helper.
    public static Action<NetServer, NetConnection, string>? ProgramSwitch;

    private static Room RoomFor(Pending join, double now, Action<string, string> log)
    {
        string key = join.Variant.Guild
            ? join.FlockId + "|" + join.Mode.Id + "|" + join.Period + "|" + join.Seed
            : join.AccountId + "|" + join.Mode.Id + "|" + join.Period + "|" + join.Seed + "|" + (++nextRoom);
        if (join.Variant.GroupSize > 1)
        {
            Room? open = rooms.Values.FirstOrDefault(r => !r.Closed && r.Key == key && r.Pilots.Count < join.Variant.GroupSize &&
                now < r.OpenedAt + CombatSimCatalog.GroupJoinSeconds);
            if (open != null) return open;
        }
        string mapId = MapId();
        Maps.Map? map = null;
        try
        {
            map = Maps.Get(mapId, log);
        }
        catch (Exception e)
        {
            log("COMBATSIM", "arena map '" + mapId + "' could not be read: " + e.Message);
        }
        var room = new Room
        {
            Id = (++nextRoom).ToString(),
            Key = join.Variant.Guild ? key : key,
            OpenedAt = now,
            MapId = mapId,
            Map = map,
            StartAt = join.Variant.GroupSize <= 1 ? -1 : now + CombatSimCatalog.GroupJoinSeconds + CombatSimCatalog.StartGraceSeconds
        };
        if (map != null && map.HasSpawn)
            map.Spawn.World(out room.SpawnX, out room.SpawnY);
        rooms[room.Id] = room;
        return room;
    }

    private static string MapId()
    {
        foreach (DungeonCatalog.Entry entry in DungeonCatalog.All())
        {
            if (entry.Type.Equals(CatalogTerrain, StringComparison.OrdinalIgnoreCase) && entry.Map.Length > 0)
                return entry.Map;
        }
        return DefaultMapId;
    }

    private static void Finish(Pilot pilot, double now, Action<string, string> log, string reason)
    {
        if (pilot.ReturnAt >= 0) return;
        double played = pilot.SpawnedAt >= 0 ? Math.Max(0, now - pilot.SpawnedAt) : 0;
        var result = new CombatSimBoard.Result
        {
            Mode = pilot.Join.Mode.Id,
            Version = pilot.Join.Mode.Version,
            Period = pilot.Join.Period,
            Seed = pilot.Join.Seed,
            Timestamp = DateTime.UtcNow,
            PilotRank = pilot.Join.PilotRank,
            PlaneClass = pilot.Join.Plane.PlaneClass,
            ProgressA = pilot.WavesCleared,
            ProgressB = 0f,
            ProgressC = 0f,
            Xp = pilot.Join.Plane.Xp,
            TimePlayed = played
        };
        CombatSimBoard.Submit(result, pilot.Join.RacerBytes, pilot.Join.RacerKey, pilot.Join.RacerName, pilot.Join.Mode.Hash, pilot.Join.Variant.Sorting);
        CombatSimSettings.RewardRule rewards = CombatSimSettings.RewardsFor(pilot.Join.Variant.Guild);
        Grant(pilot, rewards.Gold, rewards.Ingredient, rewards.IngredientAmount, log);
        var message = pilot.Server.CreateMessage();
        CombatSimWire.WriteImmediate(message, result, rewards.Gold, "gold", rewards.IngredientAmount, rewards.Ingredient);
        pilot.Server.SendMessage(message, pilot.Connection, NetDeliveryMethod.ReliableOrdered, 0);
        pilot.ReturnAt = now + ResultSeconds;
        log("COMBATSIM", pilot.Join.PlayerName + " finished (" + reason + "): wave " + pilot.WavesCleared + ", " +
            played.ToString("0.0") + "s, " + pilot.Join.Plane.Xp + " plane XP. Back to the Nexus in " + ResultSeconds.ToString("0") + "s.");
    }

    private static void Grant(Pilot pilot, int gold, string ingredient, int amount, Action<string, string> log)
    {
        using Accounts.Scope scope = Accounts.UseFor(pilot.Connection);
        if (gold > 0)
        {
            InventoryStore.Change(d =>
            {
                InventoryStore.AddCurrency(d, "gold", gold);
                return 0;
            });
        }
        if (amount > 0 && ingredient.Length > 0)
        {
            InventoryStore.Change(d => InventoryStore.AddIngredient(d, ingredient, amount));
        }
        if (gold > 0 || amount > 0)
            log("COMBATSIM", pilot.Join.PlayerName + " reward: " + gold + " gold" +
                (amount > 0 ? ", " + amount + " " + ingredient : "") + " (the Nexus welcome shows the new totals)");
    }

    private static void TellXp(NetServer server, NetConnection connection, Pilot pilot)
    {
        using Accounts.Scope scope = Accounts.UseFor(connection);
        PilotSave save = Accounts.Pilot();
        ProgressionMessages.Send(server, connection, m => ProgressionMessages.WriteClientUpdatePlayer(m, pilot.Join.Plane.CharacterId,
            pilot.Join.Plane.Xp, pilot.Join.Plane.Level, save.BaselineXp, save.Level, null, false));
    }

    private static void ApplyClimb(Room room)
    {
        if (room.Pilots.Count == 0) return;
        string variantId = room.Pilots[0].Join.Variant.Id;
        if (!CombatSimSettings.Climb(variantId)) return;
        IReadOnlyList<CombatSimSettings.WaveDef> waves = CombatSimSettings.Waves(variantId);
        int total = Math.Max(1, waves.Count);
        int cleared = Math.Clamp(room.WaveIndex + 1, 0, total);
        int target = total <= 1 ? 20 : 1 + (int)Math.Round(19.0 * cleared / total);
        target = Math.Clamp(target, 1, 20);
        int floor = ProgressionData.PlaneLevels.XpFromLevel(target);
        foreach (Pilot pilot in room.Pilots)
        {
            if (pilot.Finished || pilot.Join.Plane.Xp >= floor) continue;
            pilot.Join.Plane.Xp = floor;
            pilot.Join.Plane.Level = Math.Max(pilot.Join.Plane.Level, target);
            TellXp(pilot.Server, pilot.Connection, pilot);
        }
    }

    private static void SendBuff(NetServer server, NetConnection connection, string buffId, string characterId)
    {
        var buff = new BuffSave
        {
            Id = buffId,
            StartTicks = DateTime.UtcNow.Ticks,
            StartProcId = ProcId,
            StartCharacterId = characterId
        };
        int audit = Interlocked.Increment(ref nextAudit);
        ProgressionMessages.Send(server, connection, m => ProgressionMessages.WriteClientAddPlayerBuff(m, buff, audit));
    }

    private static void Fail(NetServer server, NetConnection connection, string error)
    {
        var message = server.CreateMessage();
        CombatSimWire.WriteJoinFail(message, error);
        server.SendMessage(message, connection, NetDeliveryMethod.ReliableOrdered, 0);
    }

    private static void NoticeFlock(Pending join, Action<string, string> log)
    {
        if (join.FlockBytes == null || join.FlockId.Length == 0) return;
        Flock? flock = FlockStore.Get(join.FlockId);
        if (flock == null) return;
        int sent = 0;
        foreach (FlockMember member in flock.Members)
        {
            if (!member.IsMember || member.UserId == join.AccountId) continue;
            Presence.Here? here = Presence.Find(member.UserId);
            if (here == null || here.Connection.Status != NetConnectionStatus.Connected) continue;
            var message = here.Server.CreateMessage();
            CombatSimWire.WriteFlockStart(message, Accounts.AccountId, join.PlayerName, join.PilotRank, join.FlockBytes, join.FlockName,
                join.Variant.Id, ProcId, ServerNetworkSettingsFile.Current.ServerName);
            here.Server.SendMessage(message, here.Connection, NetDeliveryMethod.ReliableOrdered, 0);
            sent++;
        }
        if (sent > 0)
            log("COMBATSIM", "flock notice for " + join.FlockName + " / " + join.Variant.Id + " to " + sent + " member(s)");
    }
}
