// The planes the Combat Sim menu shows. The same steps as CombatSimModeVariantConfig.GetCharacterBuilds
// and CombatSimCharBuildConfig.ProcessBuilds, then the items CreateSimCharacter fills when the preview
// calls it with a null player record (starting items, and tier gear up to tier 10).

public static class CombatSimBuilds
{
    // The order CreateSimCharacter walks: MainGun, Armor, SecondaryAttack, Engine.
    private static readonly int[] TierSlots = { ItemCatalog.SlotMainGun, ItemCatalog.SlotArmor, ItemCatalog.SlotSecondaryAttack, ItemCatalog.SlotEngine };

    public sealed class Build
    {
        public string PlaneClass = "";
        public string Variant = "default";
        public int Level = 1;
        public int EquipTier;
        public int CargoSize = 12;
    }

    public sealed class SimPlane
    {
        public string CharacterId = "";
        public string PlaneClass = "";
        public string Variant = "default";
        public int Level = 1;
        public int Xp;
        public string ModeId = "";
        public int Version;
        public int Seed;
        public int Period;
        public SavedDecoration? Decoration;
        public InvAccess Inventory = null!;
    }

    internal static List<Build> List(CombatSimCatalog.Mode mode, CombatSimCatalog.Variant variant, int period, int seed)
    {
        CombatSimRng rng = CombatSimRng.FromVariantPeriodSeed(variant.Id, period, seed);
        int count = 0;
        if (variant.SelectedCounts.Count == 1) count = variant.SelectedCounts[0];
        else if (variant.SelectedCounts.Count > 1) count = variant.SelectedCounts[rng.GetNext(variant.SelectedCounts.Count)];

        var builds = new List<Build> { new Build() };
        foreach (CombatSimCatalog.BuildStep step in variant.Builds)
            builds = Apply(step, builds, ref rng);

        foreach (CombatSimCatalog.BuildFilter filter in variant.Filters)
            Filter(filter, ref builds, count, ref rng);

        rng.Shuffle(builds);
        if (count > 0 && builds.Count > count)
        {
            while (builds.Count > count) builds.RemoveAt(builds.Count - 1);
        }
        return builds;
    }

    // Preview plane: playerRecord is null, so starting items are filled and nothing is written to a hangar.
    internal static SimPlane? Create(CombatSimCatalog.Mode mode, int period, int seed, Build build, byte[] accountId)
    {
        if (build.PlaneClass.Length == 0) return null;
        if (!PlayerData.ClassesNetIdShort.ContainsKey(build.PlaneClass)) return null;
        if (!PlayerData.VariantNetIdShort.ContainsKey(build.Variant) && build.Variant != "default")
            build.Variant = "default";

        int level = Math.Clamp(build.Level, 1, 255);
        int xp = ProgressionData.PlaneLevels.XpFromLevel(level);
        var plane = new SimPlane
        {
            CharacterId = PlayerData.ToBase64Url(PlayerData.NewCharacterId()),
            PlaneClass = build.PlaneClass,
            Variant = build.Variant,
            Level = level,
            Xp = xp,
            ModeId = mode.Id,
            Version = mode.Version,
            Seed = seed,
            Period = period,
            Decoration = PlaneDecoration.Default(build.PlaneClass, build.Variant)
        };

        var equipped = new Dictionary<string, StoredItem>(StringComparer.Ordinal);
        int tier = build.EquipTier;
        if (tier > 0)
        {
            if (tier > 10) tier = 10;
            CombatSimRng items = CombatSimRng.ForItems(mode.Id, period, seed, build.PlaneClass, build.Variant, level, build.EquipTier);
            // StandardInventory.UsedEquipmentSlots. The menu preview passes a null plane record, so the
            // loot filter keeps every item of the tier (LootElement.FilterByUsability).
            foreach (int slot in TierSlots)
            {
                string slotName = ItemCatalog.SlotName(slot);
                if (equipped.ContainsKey(slotName)) continue;
                IReadOnlyList<ItemDef> bucket = ItemCatalog.Bucket(slot, tier);
                if (bucket.Count == 0) continue;
                ItemDef picked = bucket[items.GetNext(bucket.Count)];
                StoredItem item = InventoryStore.NewItem(picked.Id);
                item.Used = true;
                equipped[slotName] = item;
            }
        }
        foreach (KeyValuePair<string, string> start in InventoryStore.StartingItems(build.PlaneClass))
        {
            if (equipped.ContainsKey(start.Key)) continue;
            StoredItem item = InventoryStore.NewItem(start.Value);
            item.Used = true;
            equipped[start.Key] = item;
        }

        var inv = new StoredInventory
        {
            CharacterId = plane.CharacterId,
            PlaneClass = build.PlaneClass,
            Equipped = equipped
        };
        var cargo = new List<StoredItem?>();
        for (int i = 0; i < build.CargoSize; i++) cargo.Add(null);
        plane.Inventory = new InvAccess { CharacterId = plane.CharacterId, Inv = inv, Cargo = cargo };
        _ = accountId;
        return plane;
    }

    private static List<Build> Apply(CombatSimCatalog.BuildStep step, List<Build> builds, ref CombatSimRng rng)
    {
        builds = ApplyStrings(step.Mode, step.PlaneClass, builds, ref rng, (copy, value) =>
        {
            copy.PlaneClass = value;
            return copy;
        });
        builds = ApplyVariants(step, builds, ref rng);
        builds = ApplyInts(step.Mode, step.Level, builds, ref rng, (copy, value) =>
        {
            copy.Level = value;
            return copy;
        });
        builds = ApplyInts(step.Mode, step.EquipTier, builds, ref rng, (copy, value) =>
        {
            copy.EquipTier = value;
            return copy;
        });
        return builds;
    }

    // Variant "*" is rolled per plane, after the shared index, so the rng stays in the client's order.
    private static List<Build> ApplyVariants(CombatSimCatalog.BuildStep step, List<Build> builds, ref CombatSimRng rng)
    {
        List<string> values = step.Variant;
        if (values.Count == 0) return builds;
        if (step.Mode == "expand" && values.Count > 1)
        {
            var next = new List<Build>(builds.Count * values.Count);
            foreach (Build build in builds)
            {
                foreach (string value in values)
                {
                    Build copy = Copy(build);
                    copy.Variant = value == "*" ? PickVariant(copy.PlaneClass, ref rng) : value;
                    if (copy.Variant.Length == 0) copy.Variant = "default";
                    next.Add(copy);
                }
            }
            return next;
        }
        if (step.Mode == "any")
        {
            foreach (Build build in builds)
            {
                string value = values[rng.GetNext(values.Count)];
                build.Variant = value == "*" ? PickVariant(build.PlaneClass, ref rng) : value;
                if (build.Variant.Length == 0) build.Variant = "default";
            }
            return builds;
        }
        int index = rng.GetNext(values.Count);
        foreach (Build build in builds)
        {
            string value = values[index];
            build.Variant = value == "*" ? PickVariant(build.PlaneClass, ref rng) : value;
            if (build.Variant.Length == 0) build.Variant = "default";
        }
        return builds;
    }

    private static List<Build> ApplyStrings(string mode, List<string> values, List<Build> builds, ref CombatSimRng rng,
        Func<Build, string, Build> set)
    {
        if (values.Count == 0) return builds;
        if (mode == "expand" && values.Count > 1)
        {
            var next = new List<Build>(builds.Count * values.Count);
            foreach (Build build in builds)
            {
                foreach (string value in values)
                    next.Add(set(Copy(build), value));
            }
            return next;
        }
        if (mode == "any")
        {
            foreach (Build build in builds)
                set(build, values[rng.GetNext(values.Count)]);
            return builds;
        }
        int index = rng.GetNext(values.Count);
        foreach (Build build in builds)
            set(build, values[index]);
        return builds;
    }

    private static List<Build> ApplyInts(string mode, List<int> values, List<Build> builds, ref CombatSimRng rng, Func<Build, int, Build> set)
    {
        if (values.Count == 0) return builds;
        if (mode == "expand" && values.Count > 1)
        {
            var next = new List<Build>(builds.Count * values.Count);
            foreach (Build build in builds)
            {
                foreach (int value in values)
                    next.Add(set(Copy(build), value));
            }
            return next;
        }
        if (mode == "any")
        {
            foreach (Build build in builds)
                set(build, values[rng.GetNext(values.Count)]);
            return builds;
        }
        int index = rng.GetNext(values.Count);
        foreach (Build build in builds)
            set(build, values[index]);
        return builds;
    }

    // "*" is rolled per plane. The class's variants are the list in playerclasses, in file order.
    private static string PickVariant(string planeClass, ref CombatSimRng rng)
    {
        if (planeClass.Length == 0) return "default";
        ConfigNode list = ConfigBinary.Get("playerclasses")[planeClass]["variants"];
        var ids = new List<string>();
        foreach (ConfigNode node in list.Items)
        {
            string id = node["id"].AsString("");
            if (id.Length > 0) ids.Add(id);
        }
        if (ids.Count == 0) return "default";
        return ids[rng.GetNext(ids.Count)];
    }

    private static void Filter(CombatSimCatalog.BuildFilter filter, ref List<Build> builds, int numberSelected, ref CombatSimRng rng)
    {
        if (filter.Options.Count == 0) return;
        if (filter.Mode == "all")
        {
            if (numberSelected <= 0 || numberSelected >= builds.Count) return;
            List<CombatSimCatalog.FilterOption> options = filter.Options;
            if (numberSelected < filter.Options.Count)
            {
                options = new List<CombatSimCatalog.FilterOption>(filter.Options);
                rng.Shuffle(options);
                while (options.Count > numberSelected) options.RemoveAt(options.Count - 1);
            }
            var picked = new List<Build>(numberSelected);
            foreach (CombatSimCatalog.FilterOption option in options)
            {
                var matching = new List<Build>();
                foreach (Build build in builds)
                {
                    if (Matches(option, build)) matching.Add(build);
                }
                if (matching.Count == 0) continue;
                Build chosen = matching[rng.GetNext(matching.Count)];
                picked.Add(chosen);
                builds.Remove(chosen);
            }
            for (int i = picked.Count; i < numberSelected && builds.Count > 0; i++)
            {
                Build chosen = builds[rng.GetNext(builds.Count)];
                picked.Add(chosen);
                builds.Remove(chosen);
            }
            builds = picked;
            return;
        }

        CombatSimCatalog.FilterOption one = filter.Options[rng.GetNext(filter.Options.Count)];
        var kept = new List<Build>();
        foreach (Build build in builds)
        {
            if (Matches(one, build)) kept.Add(build);
        }
        builds = kept;
    }

    private static bool Matches(CombatSimCatalog.FilterOption option, Build build)
    {
        if (option.PlaneClass.Count == 0) return true;
        foreach (string name in option.PlaneClass)
        {
            if (name == build.PlaneClass) return true;
        }
        return false;
    }

    private static Build Copy(Build build) => new Build
    {
        PlaneClass = build.PlaneClass,
        Variant = build.Variant,
        Level = build.Level,
        EquipTier = build.EquipTier,
        CargoSize = build.CargoSize
    };
}
