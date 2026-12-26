// One run of the server that draws the open world and exits: "SteambirdsServer.exe --preview-world <file>".
// The launcher shows that file and deletes it. Nothing is written to world-map.json or world-live.json, and world.json
// is only read (a missing key may be filled in, the same as a normal start). The server builds the real world from the
// seed when it starts.
public static class WorldPreview
{
    public const string Argument = "--preview-world";

    // True when the arguments asked for a preview (the file was written, or the reason was logged): Main stops there.
    public static bool Handle(string[] args, Action<string, string> log)
    {
        int at = Array.FindIndex(args, a => string.Equals(a, Argument, StringComparison.OrdinalIgnoreCase));
        if (at < 0) return false;
        if (at + 1 >= args.Length || args[at + 1].StartsWith('-'))
        {
            log("WORLD", "ERROR: --preview-world needs the path of the file to write");
            Environment.ExitCode = 2;
            return true;
        }

        string output = args[at + 1];
        try
        {
            if (!ConfigBinary.Loaded) ConfigBinary.Load(log);
            if (!ConfigBinary.Loaded || !WorldData.Load(log))
            {
                log("WORLD", "ERROR: " + (WorldData.LoadError.Length > 0 ? WorldData.LoadError : "the game data was not found, so the world cannot be drawn"));
                Environment.ExitCode = 2;
                return true;
            }

            try { Enemies.Start(log); }
            catch (Exception e) { log("WORLD", "units were not loaded: " + e.Message); }

            WorldSettingsFile.Start(log);
            WorldSettings settings = WorldSettingsFile.Current;
            if (settings.Seed == 0)
            {
                log("WORLD", "ERROR: seed 0 is a new random world each time the server builds it. Reroll world to preview one.");
                Environment.ExitCode = 3;
                return true;
            }

            try { WorldEnemyPools.Build(settings.Enemies.Skip, log); }
            catch (Exception e) { log("WORLD", "enemy lists were not loaded: " + e.Message); }

            WorldMap map = WorldGenerator.Build(settings.Seed, settings.SizeScale, settings.BiomeScale, settings.Layout, settings.LandFraction,
                settings.Spawn.X, settings.Spawn.Y, settings.Spawn.Rotation, settings.Spawn.SafeZoneRadius,
                WorldArenas.Requests(settings), settings.BossArenaMinDistance, log, settings.BiomeSizes, floors: false, wallDensity: settings.WallDensity);
            var sites = WorldServer.PictureSites(map, settings.Seed, settings)
                .Select(site => (site.X, site.Y, site.Region.Name, site.Arena.Length > 0))
                .ToList();
            string? folder = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            WorldLive.WriteMap(map, settings.Spawn.X, settings.Spawn.Y, sites, settings.Spawn.SafeZoneRadius,
                SteambirdsShared.WorldEnemyDensity.SpacingTiles(settings.Enemies.SiteSpacingTiles, settings.Enemies.Density), log, output);
            if (!File.Exists(output))
            {
                log("WORLD", "ERROR: the preview was not written");
                Environment.ExitCode = 2;
                return true;
            }
            log("WORLD", "preview written: " + map.Summary);
        }
        catch (Exception e)
        {
            log("WORLD", "ERROR: the preview could not be built: " + e.Message);
            Environment.ExitCode = 2;
        }
        return true;
    }
}
