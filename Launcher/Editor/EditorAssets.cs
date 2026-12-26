using SteambirdsLauncher.Core.GameData;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// A picture of the game asset drawn by SteambirdsGameFiles.exe: top view of the 3D model, lit from
// above, with the colors of the model. "Half" is half of the side of the picture in world units, so it is drawn at the
// size the object has in the game. The game textures are not in the picture (AssetRipper did not export them).
internal sealed class AssetPicture
{
    public AssetPicture(Bitmap image, double half)
    {
        Image = image;
        Half = half;
        Average = ComputeAverage(image);
    }

    private readonly Dictionary<int, Bitmap> thumbs = new Dictionary<int, Bitmap>();
    private Rectangle? content;

    public Bitmap Image { get; }
    public double Half { get; }
    public Color Average { get; }

    // The picture cut to what is drawn (the pictures have a lot of empty border) and fitted into a square of "size"
    // pixels, for the lists. Kept for the next time.
    public Bitmap Thumb(int size)
    {
        size = Math.Clamp(size, 8, 256);
        lock (thumbs)
        {
            if (thumbs.TryGetValue(size, out Bitmap? ready)) return ready;
            Rectangle box = content ??= ContentBounds(Image);
            var thumb = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(thumb))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                float scale = Math.Min((size - 2f) / box.Width, (size - 2f) / box.Height);
                float w = box.Width * scale;
                float h = box.Height * scale;
                g.DrawImage(Image, new RectangleF((size - w) / 2f, (size - h) / 2f, w, h), box, GraphicsUnit.Pixel);
            }
            thumbs[size] = thumb;
            return thumb;
        }
    }

    private static readonly Dictionary<int, Bitmap> Placeholders = new Dictionary<int, Bitmap>();

    // What a list shows for something that has no picture: a dotted square, so the names stay in line.
    public static Bitmap Placeholder(int size)
    {
        size = Math.Clamp(size, 8, 256);
        lock (Placeholders)
        {
            if (Placeholders.TryGetValue(size, out Bitmap? ready)) return ready;
            var bitmap = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            using (var pen = new Pen(Color.FromArgb(110, 128, 128, 128)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot })
            {
                g.DrawRectangle(pen, 2, 2, size - 5, size - 5);
            }
            Placeholders[size] = bitmap;
            return bitmap;
        }
    }

    // Smallest rectangle that holds every pixel that is not (almost) transparent.
    private static Rectangle ContentBounds(Bitmap image)
    {
        int minX = image.Width, minY = image.Height, maxX = -1, maxY = -1;
        BitmapData data = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var row = new byte[data.Stride];
            for (int y = 0; y < image.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, data.Stride);
                for (int x = 0; x < image.Width; x++)
                {
                    if (row[x * 4 + 3] < 24) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    maxY = y;
                }
            }
        }
        finally
        {
            image.UnlockBits(data);
        }
        if (maxX < minX || maxY < minY) return new Rectangle(0, 0, image.Width, image.Height);
        return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    private static Color ComputeAverage(Bitmap image)
    {
        long r = 0, g = 0, b = 0, count = 0;
        int step = Math.Max(1, Math.Min(image.Width, image.Height) / 16);
        for (int y = 0; y < image.Height; y += step)
        {
            for (int x = 0; x < image.Width; x += step)
            {
                Color pixel = image.GetPixel(x, y);
                if (pixel.A < 128) continue;
                r += pixel.R;
                g += pixel.G;
                b += pixel.B;
                count++;
            }
        }
        if (count == 0) return Color.Gray;
        return Color.FromArgb((int)(r / count), (int)(g / count), (int)(b / count));
    }
}

// A unit of the game (one line "unit" of units_config.txt, written by the Steambirds Quieter plugin).
internal sealed class GameUnit
{
    public string Name { get; init; } = "";
    public int Tier { get; init; }
    public double MaxHealth { get; init; }
    public double Radius { get; init; }
    public bool Wall { get; init; }
    public bool Player { get; init; }
    public bool Boss { get; init; }
    public int Weapons { get; init; }
    // Name of the prefab that draws the unit ("arte" column).
    public string Art { get; init; } = "";
    // Flight and guns, for the Enemy AI simulator.
    public double VelMin { get; init; }
    public double VelMax { get; init; }
    public double Turn { get; init; }
    public List<SteambirdsAi.AiGunStats> Guns { get; } = new List<SteambirdsAi.AiGunStats>();

    public bool Armed => Guns.Any(g => g.Damage > 0f);

    // What the simulator needs to fly and shoot this unit.
    public SteambirdsAi.AiUnitStats ToStats() => new SteambirdsAi.AiUnitStats
    {
        Name = Name,
        Art = Art,
        MaxHealth = (float)MaxHealth,
        VelMin = (float)VelMin,
        VelMax = (float)VelMax,
        Turn = (float)Turn,
        Radius = (float)Radius,
        // The game's own rules for this unit: what it regenerates and how long it cannot be hurt after it appears.
        RegenPerSecond = SteambirdsShared.UnitGameCatalog.Find(Name)?.RegenPerSecond ?? 0f,
        SpawnProtectSeconds = SteambirdsShared.SpawnProtection.Seconds(SteambirdsShared.UnitGameCatalog.Find(Name), null),
        PodSeconds = SteambirdsShared.UnitGameCatalog.Find(Name) is { UseSpawnDuration: true } pod ? Math.Max(0.01f, pod.SpawnDuration) : 0f,
        MaxHomeDistance = SteambirdsShared.UnitGameCatalog.Find(Name) is { HasMaxHomeDistance: true } home ? home.MaxHomeDistance : 0f,
        Guns = Guns.ToList()
    };
}

// Everything the editor knows about the game assets: floor pieces and walls (names by id), the units (catalog and
// pictures). Nothing here is required: without the pictures the editor draws flat colors and symbols.
internal sealed partial class EditorAssets
{
    private static readonly Regex GroundLine = new Regex(@"^ID=(-?\d+)\s+name=(.*?)\s+fourPiece=", RegexOptions.Compiled);

    private readonly Dictionary<string, double> groundHalf = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> unitHalf = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> effectHalf = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> emoteHalf = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AssetPicture?> groundPictures = new Dictionary<string, AssetPicture?>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AssetPicture?> unitPictures = new Dictionary<string, AssetPicture?>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AssetPicture?> effectPictures = new Dictionary<string, AssetPicture?>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AssetPicture?> emotePictures = new Dictionary<string, AssetPicture?>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, string> groundNames = new Dictionary<int, string>();
    private readonly Dictionary<string, GameUnit> units = new Dictionary<string, GameUnit>(StringComparer.OrdinalIgnoreCase);

    private EditorAssets(string folder)
    {
        Folder = folder;
    }

    public static EditorAssets Current { get; private set; } = new EditorAssets("");

    // Names the game shows for its units and the visual effects of its client (from the game data).
    public static IReadOnlyDictionary<string, string> UnitNames { get; private set; } = new Dictionary<string, string>();
    public static IReadOnlyList<string> EffectNames { get; private set; } = Array.Empty<string>();
    public static IReadOnlyList<string> InstantEffectNames { get; private set; } = Array.Empty<string>();

    // The ground kinds of the game (the open world's biomes, boss zones and dungeon grounds): the "world floor" choices of a map.
    public static IReadOnlyList<GameConfig.WorldTile> WorldTiles { get; private set; } = Array.Empty<GameConfig.WorldTile>();

    // Every territory, including kinds with no floor. The wall picker and the color palette use this list.
    public static IReadOnlyList<GameConfig.WorldTile> TerritoryTiles { get; private set; } = Array.Empty<GameConfig.WorldTile>();

    // Every terrain of the game (a map's "terrain"): the open world, the Nexus, the dungeons, the Combat Sim and the tutorials.
    public static IReadOnlyList<GameConfig.Terrain> Terrains { get; private set; } = Array.Empty<GameConfig.Terrain>();

    // The game's own weight of a ground piece by its name (only the pieces that do not weigh 1 are listed).
    public static IReadOnlyDictionary<string, float> GroundWeights { get; private set; } = new Dictionary<string, float>();

    // How often the game picks this ground piece: its own weight, 1 when the game does not say.
    public static float GameWeightOf(string pieceName) => GroundWeights.TryGetValue(pieceName, out float weight) ? weight : 1f;

    // True once the game's config was read, so "no engine smoke" is a real answer and not a missing file.
    public static bool EngineParticlesKnown { get; private set; }

    // Engine plumes of a unit (darkSmoke, darkSmokeSlow), from particlePositions. Empty when the unit has none.
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> EngineParticles { get; private set; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyList<string> NoEngineParticles = Array.Empty<string>();

    public static IReadOnlyList<string> EngineParticlesOf(string unit)
    {
        if (string.IsNullOrEmpty(unit)) return NoEngineParticles;
        return EngineParticles.TryGetValue(unit, out IReadOnlyList<string>? list) ? list : NoEngineParticles;
    }

    // Engine-plume mounts of a unit, with their place (x right, y ahead). Empty when the unit has none.
    public static IReadOnlyDictionary<string, IReadOnlyList<GameConfig.EngineMount>> EngineMounts { get; private set; } =
        new Dictionary<string, IReadOnlyList<GameConfig.EngineMount>>(StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyList<GameConfig.EngineMount> NoEngineMounts = Array.Empty<GameConfig.EngineMount>();

    public static IReadOnlyList<GameConfig.EngineMount> EngineMountsOf(string unit)
    {
        if (string.IsNullOrEmpty(unit)) return NoEngineMounts;
        return EngineMounts.TryGetValue(unit, out IReadOnlyList<GameConfig.EngineMount>? list) ? list : NoEngineMounts;
    }

    public static void UseGameData(GameConfig config)
    {
        UnitNames = config.UnitNames;
        EffectNames = config.EffectNames;
        InstantEffectNames = config.InstantEffectNames;
        EngineParticlesKnown = config.Loaded;
        var smoke = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, List<string>> pair in config.EngineParticles) smoke[pair.Key] = pair.Value;
        EngineParticles = smoke;
        var mounts = new Dictionary<string, IReadOnlyList<GameConfig.EngineMount>>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, List<GameConfig.EngineMount>> pair in config.EngineMounts) mounts[pair.Key] = pair.Value;
        EngineMounts = mounts;
        WorldTiles = config.WorldTiles;
        TerritoryTiles = config.TerritoryTiles;
        Terrains = config.Terrains;
        GroundWeights = config.GroundWeights;
        GunCatalog = config.Guns;
        // Units already read (the game data can arrive later, after a change of the game folder) get the mounts' real data too.
        Current.ApplyGunCatalog();
    }

    // How each mount of each unit spreads its bullets, turns as a sprinkler and follows other mounts, from the game's own config.
    public static SteambirdsAi.GunConfigCatalog GunCatalog { get; private set; } = new SteambirdsAi.GunConfigCatalog();

    // The game's config wins over the columns units_config.txt may have (an older export has none, and no export has the synchronization).
    private void ApplyGunCatalog()
    {
        if (GunCatalog.UnitCount == 0) return;
        foreach (GameUnit unit in units.Values)
        {
            foreach (SteambirdsAi.AiGunStats gun in unit.Guns) gun.Pattern = GunCatalog.Find(unit.Name, gun.Index) ?? gun.Pattern;
        }
    }

    // The effects to pick from: the ones of the game and, without game data, the ones the shipped maps use.
    public static IEnumerable<string> EffectChoices() =>
        EffectNames.Count > 0 ? EffectNames : new[] { "detectionZone_1", "detectionZone_2", "detectionZone_3", "tankShield" };

    // The name the game shows for the unit a "template" refers to ("" when the game has no text for it).
    public static string UnitDisplayName(string template)
    {
        foreach (string option in template.Split('|'))
        {
            string id = option.Trim();
            if (id.Length == 0 || id.StartsWith("auto:", StringComparison.OrdinalIgnoreCase)) continue;
            if (UnitNames.TryGetValue(id, out string? text) && text.Length > 0) return text;
        }
        return "";
    }

    // The name a new enemy type or formation takes from its game unit: the unit id, plus the name the game shows when that is another word
    // (spotter + Klaxon = spotter_klaxon). Lowercase letters, digits and _. Empty when the unit is empty or only an auto: choice.
    public static string UnitKeyName(string template)
    {
        string unit = template.Split('|').Select(o => o.Trim()).FirstOrDefault(o => o.Length > 0 && !o.StartsWith("auto:", StringComparison.OrdinalIgnoreCase)) ?? "";
        string id = SteambirdsAi.AiCatalog.CleanId(unit);
        if (id.Length == 0) return "";
        string shown = SteambirdsAi.AiCatalog.CleanId(UnitDisplayName(unit));
        return shown.Length == 0 || id == shown || id.EndsWith("_" + shown, StringComparison.Ordinal) ? id : id + "_" + shown;
    }

    public string Folder { get; }
    public bool HasPictures { get; private set; }

    // The pictures of the looping visual effects (folder "effects", drawn by plugin 1.24.0 and later). They are a separate set: an
    // older export has the floor and unit pictures and no effects.
    public bool HasEffectPictures { get; private set; }

    // The pictures of the quick chats the game draws over a unit (folder "emotes", plugin 1.34.0 and later): the icons of an AI
    // state's "Icon over the head". An older export has none.
    public bool HasEmotePictures { get; private set; }
    public bool HasGroundNames => groundNames.Count > 0;
    public bool HasUnits => units.Count > 0;
    public IReadOnlyDictionary<int, string> GroundNames => groundNames;
    public IReadOnlyDictionary<string, GameUnit> Units => units;

    // The units every list of the launcher offers (the Enemy AI tab, the unit pickers of the map editor and of the open world's
    // enemies): all of the game's units, so the lists agree. The Enemy AI tab can still hide the ones with no guns.
    public IEnumerable<GameUnit> ListedUnits => units.Values;

    public static string DefaultFolder => Path.Combine(LauncherPaths.DataFolder, "editor-assets");

    // Reads what exists; never throws (a missing or broken file only leaves that part empty).
    public static EditorAssets Load(string? gameFolder)
    {
        var assets = new EditorAssets(DefaultFolder);
        assets.ReadThumbs();
        assets.ReadGroundNames(gameFolder);
        assets.ReadUnits(gameFolder);
        Current = assets;
        return assets;
    }

    // ------------------------------------------------------------------ names and catalogs

    public string GroundName(int id) => groundNames.TryGetValue(id, out string? name) ? name : "";

    // The ids of the pieces "<tag>_<kind>_NN" (kind "center" = the floor, otherwise the name of the scatter), in the order of NN.
    public int[] GroundIdsOfTag(string tag, string kind)
    {
        string prefix = tag + "_" + kind + "_";
        var found = new List<(int Number, int Id)>();
        foreach (KeyValuePair<int, string> pair in groundNames)
        {
            if (!pair.Value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            string tail = pair.Value.Substring(prefix.Length);
            if (tail.Length > 0 && tail.All(char.IsDigit) && int.TryParse(tail, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
                found.Add((number, pair.Key));
        }
        return found.OrderBy(x => x.Number).ThenBy(x => x.Id).Select(x => x.Id).ToArray();
    }

    // The floor pieces of a ground tag ("lowlands" -> lowlands_center_01...).
    public int[] CenterPiecesOf(string tag) => GroundIdsOfTag(tag, "center");

    // Unit of the game a "template" of the map refers to: the first option of "a|b|auto:fraco" that exists.
    public GameUnit? FindUnit(string template)
    {
        foreach (string option in template.Split('|'))
        {
            string name = option.Trim();
            if (name.Length == 0 || name.StartsWith("auto:", StringComparison.OrdinalIgnoreCase)) continue;
            if (units.TryGetValue(name, out GameUnit? unit)) return unit;
        }
        return null;
    }

    // Picture of a game unit, from its name or from a "template" of the map (null without pictures).
    public AssetPicture? PictureOfUnit(string template)
    {
        if (!HasPictures || template.Length == 0) return null;
        GameUnit? unit = FindUnit(template);
        return unit == null || unit.Art.Length == 0 ? null : UnitPicture(unit.Art);
    }

    // Picture of a floor piece or decoration, by its name or, without a name, by its id in ground_assets.txt.
    public AssetPicture? PictureOfGround(string name, int id = -1)
    {
        if (!HasPictures) return null;
        if (name.Length == 0 && id >= 0) name = GroundName(id);
        return name.Length == 0 ? null : GroundPicture(name);
    }

    // Half the width, in world units, a picture gets when thumbs.json does not say (the units are about this big).
    private const double DefaultHalf = 1.5;

    private void ReadThumbs()
    {
        try
        {
            string path = Path.Combine(Folder, "thumbs.json");
            if (File.Exists(path))
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
                ReadHalves(document.RootElement, "ground", groundHalf);
                ReadHalves(document.RootElement, "units", unitHalf);
                ReadHalves(document.RootElement, "effects", effectHalf);
                ReadHalves(document.RootElement, "emotes", emoteHalf);
                ReadShots(document.RootElement);
            }
            HasPictures = groundHalf.Count > 0 || unitHalf.Count > 0 || HasPictureFiles("units") || HasPictureFiles("ground");
            HasEffectPictures = effectHalf.Count > 0 || HasPictureFiles("effects");
            HasEmotePictures = emoteHalf.Count > 0 || HasPictureFiles("emotes");
        }
        catch
        {
            // No pictures: flat colors.
        }
    }

    private bool HasPictureFiles(string subfolder)
    {
        try
        {
            string folder = Path.Combine(Folder, subfolder);
            return Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.png").Any();
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static void ReadHalves(JsonElement root, string section, Dictionary<string, double> target)
    {
        if (!root.TryGetProperty(section, out JsonElement list) || list.ValueKind != JsonValueKind.Object) return;
        foreach (JsonProperty entry in list.EnumerateObject())
        {
            if (entry.Value.ValueKind == JsonValueKind.Object &&
                entry.Value.TryGetProperty("half", out JsonElement half) && half.TryGetDouble(out double value))
                target[entry.Name] = value;
        }
    }

    private void ReadGroundNames(string? gameFolder)
    {
        var places = new List<string>
        {
            Path.Combine(Folder, "ground_assets.txt"),
            LauncherPaths.ServerFile(Path.Combine("data", "ground_assets.txt"))
        };
        if (!string.IsNullOrWhiteSpace(gameFolder)) places.Add(Path.Combine(GameInstall.BepInExFolder(gameFolder), "ground_assets.txt"));

        foreach (string path in places)
        {
            try
            {
                if (!File.Exists(path)) continue;
                foreach (string line in TextFiles.ReadLinesShared(path))
                {
                    Match match = GroundLine.Match(line);
                    if (!match.Success) continue;
                    if (int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
                        groundNames[id] = match.Groups[2].Value;
                }
                if (groundNames.Count > 0) return;
            }
            catch
            {
                // Try the next place.
            }
        }
    }

    // units_config.txt: "unit <name> <hash> <tier> <maxHealth> <baseHealth> <minSpeed> <maxSpeed> <turn> <radius>
    // <capsule> <birthTime> <homeDistance> <wall> <player> <boss> <islandMin> <islandMax> <weapons> <art> <marks>", TAB separated.
    private void ReadUnits(string? gameFolder)
    {
        var places = new List<string>
        {
            LauncherPaths.ServerFile(Path.Combine("data", "units_config.txt")),
            Path.Combine(Folder, "units_config.txt")
        };
        if (!string.IsNullOrWhiteSpace(gameFolder)) places.Add(Path.Combine(GameInstall.BepInExFolder(gameFolder), "units_config.txt"));

        foreach (string path in places)
        {
            try
            {
                if (!File.Exists(path)) continue;
                foreach (string line in TextFiles.ReadLinesShared(path))
                {
                    if (ReadBulletSpacing(line)) continue;
                    if (line.StartsWith("gun\t", StringComparison.Ordinal))
                    {
                        // gun <unit> <index> <name> <mode> <angle> <arc> <slew> <rof> <burst> <cooldown> <damage> <speed> <duration> <range> <multi> <offsetX> <offsetY> <group> <bulletTurn> [gunType]
                        string[] g = line.Split('\t');
                        if (g.Length < 19 || !units.TryGetValue(g[1], out GameUnit? owner)) continue;
                        owner.Guns.Add(new SteambirdsAi.AiGunStats
                        {
                            Index = (int)ParseNumber(g[2]),
                            Name = g[3],
                            Mode = (int)ParseNumber(g[4]),
                            Angle = (float)ParseNumber(g[5]),
                            Arc = (float)ParseNumber(g[6]),
                            FireRate = (float)ParseNumber(g[8]),
                            Burst = Math.Max(1, (int)ParseNumber(g[9])),
                            Reload = (float)ParseNumber(g[10]),
                            Damage = (float)ParseNumber(g[11]),
                            Speed = (float)ParseNumber(g[12]),
                            Duration = (float)ParseNumber(g[13]),
                            Range = (float)ParseNumber(g[14]),
                            Multi = Math.Max(1, (int)ParseNumber(g[15])),
                            SlewRate = (float)ParseNumber(g[7]),
                            OffsetX = (float)ParseNumber(g[16]),
                            OffsetY = (float)ParseNumber(g[17]),
                            Group = (int)ParseNumber(g[18]),
                            BulletTurn = g.Length > 19 ? (float)ParseNumber(g[19]) : 0f,
                            GunType = g.Length > 20 ? g[20] : "",
                            Pattern = SteambirdsAi.GunPattern.Parse(g),
                            Look = ParseBulletLook(g)
                        });
                        continue;
                    }
                    if (!line.StartsWith("unit\t", StringComparison.Ordinal)) continue;
                    string[] f = line.Split('\t');
                    if (f.Length < 20) continue;
                    units[f[1]] = new GameUnit
                    {
                        Name = f[1],
                        Tier = (int)ParseNumber(f[3]),
                        MaxHealth = ParseNumber(f[4]),
                        VelMin = ParseNumber(f[6]),
                        VelMax = ParseNumber(f[7]),
                        Turn = ParseNumber(f[8]),
                        Radius = ParseNumber(f[9]),
                        Wall = f[13] == "1",
                        Player = f[14] == "1",
                        Boss = f[15] == "1",
                        Weapons = (int)ParseNumber(f[18]),
                        Art = f[19]
                    };
                }
                if (units.Count > 0)
                {
                    ApplyGunCatalog();
                    return;
                }
            }
            catch
            {
                // Try the next place.
            }
        }
    }

    private static double ParseNumber(string text)
    {
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : 0;
    }

    // ------------------------------------------------------------------ pictures

    // Picture of a floor piece, wall or decoration by its name in the game (case does not matter). Null when there is none.
    public AssetPicture? GroundPicture(string name)
    {
        return LoadPicture(groundPictures, groundHalf, "ground", name, HasPictures);
    }

    // Picture of the art (prefab) of a unit.
    public AssetPicture? UnitPicture(string art)
    {
        return LoadPicture(unitPictures, unitHalf, "units", art, HasPictures);
    }

    // Picture of a looping visual effect (statefulEffects name, case does not matter). Null when there is none. Its Half is how far
    // the effect reaches from the unit that carries it, in world units, and the picture is centered on that unit.
    public AssetPicture? EffectPicture(string name)
    {
        return LoadPicture(effectPictures, effectHalf, "effects", name, HasEffectPictures);
    }

    // Picture of a quick chat drawn over a unit (its id, such as Enemy_Exclamation; case does not matter). Null when there is none.
    public AssetPicture? EmotePicture(string id)
    {
        return LoadPicture(emotePictures, emoteHalf, "emotes", id, HasEmotePictures);
    }

    // First picture that exists among the names ("tag_wall_01", "tag_wall_02"...).
    public AssetPicture? FirstGroundPicture(params string[] names)
    {
        foreach (string name in names)
        {
            AssetPicture? picture = GroundPicture(name);
            if (picture != null) return picture;
        }
        return null;
    }

    private AssetPicture? LoadPicture(Dictionary<string, AssetPicture?> cache, Dictionary<string, double> halves, string subfolder, string name, bool available)
    {
        if (name.Length == 0 || !available) return null;
        if (cache.TryGetValue(name, out AssetPicture? cached)) return cached;

        AssetPicture? picture = null;
        string key = name.ToLowerInvariant();
        string file = Path.Combine(Folder, subfolder, key + ".png");
        bool known = halves.TryGetValue(key, out double half);
        // A picture thumbs.json does not mention (an older list, or none) still shows: the list only gives the size of each one.
        if (!known && File.Exists(file))
        {
            half = DefaultHalf;
            known = true;
        }
        if (known)
        {
            try
            {
                string path = file;
                if (File.Exists(path))
                {
                    // Copy into a bitmap of our own so the file is not kept open.
                    using Image loaded = Image.FromFile(path);
                    var copy = new Bitmap(loaded.Width, loaded.Height, PixelFormat.Format32bppPArgb);
                    using (Graphics graphics = Graphics.FromImage(copy)) graphics.DrawImage(loaded, 0, 0, loaded.Width, loaded.Height);
                    picture = new AssetPicture(copy, half);
                }
            }
            catch
            {
                picture = null;
            }
        }
        cache[name] = picture;
        return picture;
    }
}
