using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace SteambirdsLauncher.Core;

// Updates a release install from the latest GitHub release.
//
// The zip is the one Build launcher release.ps1 publishes (SteambirdsLauncher-<version>-win-x64.zip). Copying it
// over the install replaces the programs, lang\, plugin\, the READMEs and server\defaults\. It does not replace a
// file the player owns: launcher.json, logs, accounts, the game data, and the maps, rooms, AI, loot tables and host
// settings that already exist (those are created from server\defaults\ only when missing). See docs\recomplauncher.md.
//
// The running exe cannot replace itself. The launcher copies itself to a temp folder, that copy waits until this
// process has exited, then it applies the zip and starts the launcher again.
//
// Nothing here runs when RecompLauncher started the launcher (RECOMPLAUNCHER=1): RecompLauncher brings each release.
internal static class SelfUpdate
{
    // A release zip larger than this is refused. The published zip is about 140 MB.
    private const long MaxZipBytes = 1024L * 1024L * 1024L;

    private static readonly HttpClient Http = CreateHttp();

    private static readonly string[] PlayerServerFolders =
    {
        "accounts", "data", "catalog", "client-uploads", "death-clips", "logs", "_backup", "maptest"
    };

    // Content the player edits. A release carries it under server\defaults\, and only a README may sit next to the server.
    private static readonly string[] PlayerContentFolders = { "maps", "loot_tables", "ai", "procedural_dungeons" };

    public enum BlockReason
    {
        None,
        RecompLauncher,
        ProjectFolder,
        NotPublished
    }

    public sealed class Release
    {
        public string Version { get; init; } = "";
        public string PageUrl { get; init; } = "";
        public string DownloadUrl { get; init; } = "";
        public long Size { get; init; }
        public string Sha256 { get; init; } = "";
        // The release text GitHub stores on the release (the short notes). Empty when the check did not read one.
        public string Body { get; init; } = "";
    }

    public sealed class CheckResult
    {
        public Release? Release { get; init; }
        public bool UpdateAvailable { get; init; }
        public string? Error { get; init; }

        public static CheckResult Failed(string error) => new CheckResult { Error = error };
    }

    public static bool RunsUnderRecompLauncher =>
        string.Equals(Environment.GetEnvironmentVariable("RECOMPLAUNCHER"), "1", StringComparison.Ordinal);

    // A single-file publish has an empty assembly location. A build from dotnet run does not, and copying that exe
    // out of its folder would not bring the dlls it needs.
    public static bool IsSingleFile => string.IsNullOrEmpty(typeof(SelfUpdate).Assembly.Location);

    public static BlockReason WhyBlocked()
    {
        if (RunsUnderRecompLauncher) return BlockReason.RecompLauncher;
        if (IsInsideProject(LauncherPaths.BaseFolder)) return BlockReason.ProjectFolder;
        if (!IsSingleFile) return BlockReason.NotPublished;
        return BlockReason.None;
    }

    public static string BlockText(BlockReason reason) => reason switch
    {
        BlockReason.RecompLauncher => L.T("RecompLauncher updates this install, so this launcher does not."),
        BlockReason.ProjectFolder => L.T("This folder is inside the project, so the launcher will not replace it. The update is for a folder where a release was extracted."),
        BlockReason.NotPublished => L.T("This build cannot install an update by itself. Download the zip from the release page."),
        _ => ""
    };

    // True when `folder` is the git checkout (or a folder inside it), so an update would overwrite the project.
    public static bool IsInsideProject(string folder)
    {
        try
        {
            var dir = new DirectoryInfo(folder);
            for (int n = 0; n < 8 && dir != null; n++, dir = dir.Parent)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, ".git"))) return true;
            }
        }
        catch
        {
            // A path that cannot be read is not the project folder.
        }
        return false;
    }

    public static bool IsNewer(string latest, string current) =>
        TryParseVersion(latest, out Version? newer) && TryParseVersion(current, out Version? have) && newer > have;

    public static async Task<CheckResult> CheckAsync(CancellationToken cancel)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancel, timeout.Token);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/" + LauncherInfo.GitHubRepo + "/releases/latest");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
            using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                return CheckResult.Failed(L.T("GitHub did not answer (too many checks). Try again in a little while."));
            if (!response.IsSuccessStatusCode)
                return CheckResult.Failed(L.F("GitHub answered {0}.", (int)response.StatusCode));
            if (!IsTrusted(response.RequestMessage?.RequestUri))
                return CheckResult.Failed(L.T("Could not check for updates: the answer did not come from GitHub."));

            using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(linked.Token).ConfigureAwait(false));
            return ReadRelease(document.RootElement);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return CheckResult.Failed(L.T("Could not check for updates: the check took too long."));
        }
        catch (Exception e)
        {
            return CheckResult.Failed(L.F("Could not check for updates: {0}", e.Message));
        }
    }

    // Downloads the zip (or reuses a copy in the temp folder whose hash matches) and checks that it is a launcher release.
    public static async Task DownloadAsync(Release release, IProgress<string>? progress, CancellationToken cancel)
    {
        if (release.Size > MaxZipBytes) throw new IOException(L.T("The release file is too large to download."));
        if (!IsTrusted(UriOf(release.DownloadUrl))) throw new IOException(L.T("Could not check for updates: the answer did not come from GitHub."));
        NeedFreeSpace(Path.GetTempPath(), release.Size + 64L * 1024L * 1024L);
        NeedFreeSpace(LauncherPaths.BaseFolder, Math.Max(release.Size, 256L * 1024L * 1024L));

        string dest = ZipCachePath(release.Version);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        if (await CachedZipIsGood(dest, release, progress, cancel).ConfigureAwait(false)) return;

        string partial = dest + ".partial";
        bool finished = false;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancel, timeout.Token);
            progress?.Report(L.F("Downloading version {0}...", release.Version));
            using var response = await Http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new IOException(L.F("GitHub answered {0}.", (int)response.StatusCode));
            if (!IsTrusted(response.RequestMessage?.RequestUri))
                throw new IOException(L.T("Could not check for updates: the answer did not come from GitHub."));

            long total = response.Content.Headers.ContentLength ?? release.Size;
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var input = await response.Content.ReadAsStreamAsync(linked.Token).ConfigureAwait(false))
            await using (var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                var buffer = new byte[81920];
                long done = 0;
                long lastReport = 0;
                while (true)
                {
                    int read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), linked.Token).ConfigureAwait(false);
                    if (read == 0) break;
                    await output.WriteAsync(buffer.AsMemory(0, read), linked.Token).ConfigureAwait(false);
                    sha.AppendData(buffer.AsSpan(0, read));
                    done += read;
                    if (done > MaxZipBytes) throw new IOException(L.T("The release file is too large to download."));
                    long now = Environment.TickCount64;
                    if (now - lastReport > 200)
                    {
                        lastReport = now;
                        progress?.Report(total > 0
                            ? L.F("Downloaded {0} of {1}.", FormatSize(done), FormatSize(total))
                            : L.F("Downloaded {0}.", FormatSize(done)));
                    }
                }
                string got = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
                if (release.Sha256.Length > 0 && !string.Equals(got, release.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(L.T("The download does not match the release. Nothing was changed."));
            }

            if (File.Exists(dest)) File.Delete(dest);
            File.Move(partial, dest);
            finished = true;
            AssertLauncherZip(dest);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw new IOException(L.T("The download took too long and was stopped. Nothing was changed."));
        }
        finally
        {
            if (!finished && File.Exists(partial))
            {
                try { File.Delete(partial); } catch { /* the next download overwrites it */ }
            }
        }
    }

    public static string ZipCachePath(string version) =>
        Path.Combine(Path.GetTempPath(), "SteambirdsReviveUpdate", "SteambirdsLauncher-" + SafeVersion(version) + "-win-x64.zip");

    // Copies this exe to a temp folder and starts it with --apply-update. The copy waits for this process to end.
    public static Process StartHelper(string installDir, string version)
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
            throw new IOException(L.T("The update could not start: the launcher program was not found."));

        string helperDir = Path.Combine(Path.GetTempPath(), "SteambirdsReviveUpdate", "helper-" + Environment.ProcessId);
        Directory.CreateDirectory(helperDir);
        string helperExe = Path.Combine(helperDir, "SteambirdsLauncher.exe");
        CopyShared(exe, helperExe);

        var request = new ApplyRequest
        {
            Zip = ZipCachePath(version),
            Install = Path.GetFullPath(installDir),
            Data = LauncherPaths.HasDataFolder ? LauncherPaths.DataFolder : "",
            Pid = Environment.ProcessId
        };
        string jsonPath = Path.Combine(helperDir, "apply.json");
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(request));

        var start = new ProcessStartInfo(helperExe)
        {
            WorkingDirectory = helperDir,
            UseShellExecute = false
        };
        start.ArgumentList.Add("--apply-update");
        start.ArgumentList.Add(jsonPath);
        return Process.Start(start) ?? throw new IOException(L.T("The update could not start: the helper did not open."));
    }

    // Runs in the temp copy of the launcher. Returns a process exit code.
    public static int ApplyFromFile(string jsonPath, Action<string> tell)
    {
        ApplyRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<ApplyRequest>(File.ReadAllText(jsonPath));
        }
        catch (Exception e)
        {
            tell(L.F("The update could not start: {0}", e.Message));
            return 1;
        }
        if (request == null || request.Install.Length == 0 || request.Zip.Length == 0)
        {
            tell(L.T("The update could not start: the downloaded release was not found."));
            return 1;
        }

        // With a data folder (--data), launcher.json and logs\ are there, not next to the programs.
        string written = request.Data.Length > 0 ? request.Data : request.Install;
        LauncherPaths.LangFolderOverride = Path.Combine(request.Install, "lang");
        L.Load(ReadLanguage(Path.Combine(written, "launcher.json")), out _);

        string logPath = Path.Combine(written, "logs", "launcher-update.txt");
        try
        {
            if (!WaitForExit(request.Pid, TimeSpan.FromSeconds(60)))
            {
                tell(L.T("The launcher did not close, so the update stopped."));
                return 1;
            }
            Thread.Sleep(500);
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            void Log(string line) => File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine);
            Log("applying " + request.Zip);
            ApplyZip(request.Zip, request.Install, Log);
            Log("applied");
            try { File.Delete(request.Zip); } catch { /* the zip is only a cache */ }
            StartLauncher(request.Install, request.Data);
            return 0;
        }
        catch (Exception e)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
                File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  failed: " + e.Message + Environment.NewLine);
            }
            catch
            {
                // The dialog still says what failed.
            }
            tell(L.F("The update failed. The launcher will open again.\n\n{0}\n\nDetails: {1}", e.Message, logPath));
            try { StartLauncher(request.Install, request.Data); } catch { /* the dialog is the result */ }
            return 1;
        }
    }

    // True when this relative path (no leading slash) must not be written. A ".." segment is refused.
    internal static bool ShouldSkip(string relative)
    {
        string path = relative.Replace('/', '\\').TrimStart('\\');
        if (path.Length == 0 || path.Split('\\').Contains("..")) return true;
        if (path.Equals("launcher.json", StringComparison.OrdinalIgnoreCase)) return true;
        if (path.Equals("logs", StringComparison.OrdinalIgnoreCase) || path.StartsWith("logs\\", StringComparison.OrdinalIgnoreCase)) return true;
        if (path.Equals("editor-assets", StringComparison.OrdinalIgnoreCase) || path.StartsWith("editor-assets\\", StringComparison.OrdinalIgnoreCase)) return true;

        if (path.Equals("server\\defaults-delivered.txt", StringComparison.OrdinalIgnoreCase)) return true;
        if (path.Equals("server\\flocks.json", StringComparison.OrdinalIgnoreCase)) return true;
        if (path.Equals("server\\world-map.json", StringComparison.OrdinalIgnoreCase)) return true;
        if (path.Equals("server\\world-live.json", StringComparison.OrdinalIgnoreCase)) return true;
        if (path.Equals("server\\world-enemies.json", StringComparison.OrdinalIgnoreCase)) return true;
        if (path.Equals("server\\world-enemy-defaults.json", StringComparison.OrdinalIgnoreCase)) return true;
        if (path.Equals("server\\world-request-result.json", StringComparison.OrdinalIgnoreCase)) return true;

        foreach (string folder in PlayerServerFolders)
        {
            string prefix = "server\\" + folder;
            if (path.Equals(prefix, StringComparison.OrdinalIgnoreCase) || path.StartsWith(prefix + "\\", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        foreach (string folder in PlayerContentFolders)
        {
            string prefix = "server\\" + folder + "\\";
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        // A host settings file at the server root (an old zip still had them there). appsettings.json is the server's own and is replaced.
        if (path.StartsWith("server\\", StringComparison.OrdinalIgnoreCase) && path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            string rest = path["server\\".Length..];
            if (!rest.Contains('\\') && !rest.Equals("appsettings.json", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    internal static void ApplyZip(string zipPath, string installDir, Action<string>? log)
    {
        string install = Path.GetFullPath(installDir);
        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        string root = PackageRoot(zip);
        string prefix = install.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var files = new List<(ZipArchiveEntry Entry, string Relative, string Dest)>();
        int kept = 0;
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            if (name.Length == 0 || name.EndsWith('/')) continue;
            if (!name.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
            string relative = name[root.Length..];
            if (relative.Length == 0 || ShouldSkip(relative))
            {
                kept++;
                continue;
            }
            string dest = Path.GetFullPath(Path.Combine(install, relative.Replace('/', '\\')));
            if (!dest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                kept++;
                continue;
            }
            files.Add((entry, relative, dest));
        }
        if (!files.Any(f => f.Relative.Equals("SteambirdsLauncher.exe", StringComparison.OrdinalIgnoreCase)) ||
            !files.Any(f => f.Relative.Replace('\\', '/').Equals("server/SteambirdsServer.exe", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(L.T("The downloaded file is not a launcher release."));

        // The launcher exe goes last, so a failure earlier leaves the old program able to try again.
        files.Sort((a, b) => Rank(a.Relative).CompareTo(Rank(b.Relative)));
        foreach ((ZipArchiveEntry entry, string relative, string dest) in files)
        {
            // Second check: a settings file, a map, a room or an AI must not be written even if it was queued.
            if (ShouldSkip(relative))
            {
                kept++;
                log?.Invoke("kept " + relative);
                continue;
            }
            if (Directory.Exists(dest))
                throw new IOException(L.F("A file of the update could not be replaced: {0}", relative));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            string temp = dest + ".update-new";
            try
            {
                if (File.Exists(temp)) File.Delete(temp);
                entry.ExtractToFile(temp, overwrite: false);
                ReplaceFile(temp, dest);
            }
            catch (Exception e) when (e is not InvalidDataException)
            {
                throw new IOException(L.F("A file of the update could not be replaced: {0}", relative) + " " + e.Message);
            }
            finally
            {
                if (File.Exists(temp)) try { File.Delete(temp); } catch { /* replaced, or the error above names it */ }
            }
        }
        log?.Invoke("updated " + files.Count + " files; left " + kept + " player files alone");
    }

    internal static void RunSelfTest()
    {
        Expect(IsNewer("0.11.0", "0.10.1"), "0.11.0 should be newer than 0.10.1");
        Expect(IsNewer("v0.12.0", "0.11.0"), "a v prefix should still compare");
        Expect(!IsNewer("0.11.0", "0.11.0"), "the same version is not an update");
        Expect(!IsNewer("0.10.0", "0.11.0"), "an older release is not an update");
        Expect(!IsInsideProject(Path.Combine(Path.GetTempPath(), "steambirds-update-selftest-" + Guid.NewGuid().ToString("N"))), "a temp folder is not the project");
        string? builtAt = Path.GetDirectoryName(typeof(SelfUpdate).Assembly.Location);
        if (!string.IsNullOrEmpty(builtAt)) Expect(IsInsideProject(builtAt), "the project build should be inside the checkout");

        Expect(ShouldSkip("launcher.json"), "launcher.json");
        Expect(ShouldSkip("logs\\launcher-update.txt"), "logs");
        Expect(ShouldSkip("editor-assets\\x.png"), "editor pictures");
        Expect(ShouldSkip("server\\accounts\\a\\account.json"), "accounts");
        Expect(ShouldSkip("server\\data\\configBinary"), "game data");
        Expect(ShouldSkip("server\\defaults-delivered.txt"), "delivered list");
        Expect(ShouldSkip("server\\flocks.json"), "flocks");
        Expect(ShouldSkip("server\\progression.json"), "host settings at the server root");
        Expect(!ShouldSkip("server\\appsettings.json"), "appsettings is replaced");
        Expect(ShouldSkip("server\\maps\\mine.json"), "a map the player has");
        Expect(!ShouldSkip("server\\maps\\README.md"), "a README is replaced");
        Expect(ShouldSkip("server\\procedural_dungeons\\dungeon_bomb\\_dungeonhost.json"), "a host file");
        Expect(!ShouldSkip("server\\defaults\\progression.json"), "defaults are replaced");
        Expect(!ShouldSkip("server\\defaults\\maps\\added.json"), "a new default map");
        Expect(!ShouldSkip("server\\defaults\\procedural_dungeons\\d\\_dungeonhost.json"), "a default host file");
        Expect(!ShouldSkip("lang\\pt-BR.json"), "languages");
        Expect(!ShouldSkip("plugin\\QuieterPlugin.dll"), "the plugin");
        Expect(ShouldSkip("..\\outside.txt"), "a path that climbs out");

        string root = Path.Combine(Path.GetTempPath(), "steambirds-update-selftest-" + Guid.NewGuid().ToString("N"));
        string install = Path.Combine(root, "install");
        string zipPath = Path.Combine(root, "release.zip");
        try
        {
            Directory.CreateDirectory(install);
            Write(install, "launcher.json", "KEEP-SETTINGS");
            Write(install, "server\\accounts\\a\\account.json", "KEEP-ACCOUNT");
            Write(install, "server\\maps\\mine.json", "KEEP-MAP");
            Write(install, "server\\maps\\README.md", "OLD-README");
            Write(install, "server\\progression.json", "KEEP-PROGRESSION");
            Write(install, "server\\dungeons.json", "KEEP-DUNGEONS");
            Write(install, "server\\enemies.json", "KEEP-ENEMIES");
            Write(install, "server\\items.json", "KEEP-ITEMS");
            Write(install, "server\\network.json", "KEEP-NETWORK");
            Write(install, "server\\world.json", "KEEP-WORLD");
            Write(install, "server\\crafting.json", "KEEP-CRAFTING");
            Write(install, "server\\stores.json", "KEEP-STORES");
            Write(install, "server\\quests.json", "KEEP-QUESTS");
            Write(install, "server\\social.json", "KEEP-SOCIAL");
            Write(install, "server\\unit-origins.json", "KEEP-ORIGINS");
            Write(install, "server\\procedural_dungeons\\dungeon_bomb\\_dungeonhost.json", "KEEP-HOST");
            Write(install, "server\\procedural_dungeons\\dungeon_bomb\\rooms\\my_room.json", "KEEP-ROOM");
            Write(install, "server\\ai\\brains\\dungeons\\bomb\\my_ai.json", "KEEP-AI");
            Write(install, "server\\ai\\formations\\world\\my_formation.json", "KEEP-FORMATION");
            Write(install, "server\\defaults\\maps\\old.json", "OLD-DEFAULT");
            Write(install, "SteambirdsLauncher.exe", "OLD-LAUNCHER");
            Write(install, "server\\SteambirdsServer.exe", "OLD-SERVER");
            Write(install, "lang\\pt-BR.json", "OLD-LANG");

            using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                Add(zip, "SteambirdsLauncher/SteambirdsLauncher.exe", "NEW-LAUNCHER");
                Add(zip, "SteambirdsLauncher/server/SteambirdsServer.exe", "NEW-SERVER");
                Add(zip, "SteambirdsLauncher/server/appsettings.json", "NEW-APP");
                Add(zip, "SteambirdsLauncher/server/progression.json", "NEW-PROGRESSION");
                Add(zip, "SteambirdsLauncher/server/dungeons.json", "NEW-DUNGEONS");
                Add(zip, "SteambirdsLauncher/server/enemies.json", "NEW-ENEMIES");
                Add(zip, "SteambirdsLauncher/server/items.json", "NEW-ITEMS");
                Add(zip, "SteambirdsLauncher/server/network.json", "NEW-NETWORK");
                Add(zip, "SteambirdsLauncher/server/world.json", "NEW-WORLD");
                Add(zip, "SteambirdsLauncher/server/crafting.json", "NEW-CRAFTING");
                Add(zip, "SteambirdsLauncher/server/stores.json", "NEW-STORES");
                Add(zip, "SteambirdsLauncher/server/quests.json", "NEW-QUESTS");
                Add(zip, "SteambirdsLauncher/server/social.json", "NEW-SOCIAL");
                Add(zip, "SteambirdsLauncher/server/unit-origins.json", "NEW-ORIGINS");
                Add(zip, "SteambirdsLauncher/server/maps/README.md", "NEW-README");
                Add(zip, "SteambirdsLauncher/server/maps/fromzip.json", "SHOULD-NOT-LAND");
                Add(zip, "SteambirdsLauncher/server/procedural_dungeons/dungeon_bomb/rooms/my_room.json", "NEW-ROOM");
                Add(zip, "SteambirdsLauncher/server/procedural_dungeons/dungeon_bomb/rooms/fromzip.json", "SHOULD-NOT-LAND");
                Add(zip, "SteambirdsLauncher/server/ai/brains/dungeons/bomb/my_ai.json", "NEW-AI");
                Add(zip, "SteambirdsLauncher/server/ai/brains/fromzip.json", "SHOULD-NOT-LAND");
                Add(zip, "SteambirdsLauncher/server/ai/formations/world/my_formation.json", "NEW-FORMATION");
                Add(zip, "SteambirdsLauncher/server/defaults/maps/old.json", "NEW-DEFAULT");
                Add(zip, "SteambirdsLauncher/server/defaults/maps/added.json", "ADDED");
                Add(zip, "SteambirdsLauncher/server/defaults/procedural_dungeons/dungeon_bomb/_dungeonhost.json", "NEW-DEFAULT-HOST");
                Add(zip, "SteambirdsLauncher/server/accounts/a/account.json", "BAD-ACCOUNT");
                Add(zip, "SteambirdsLauncher/server/procedural_dungeons/dungeon_bomb/_dungeonhost.json", "BAD-HOST");
                Add(zip, "SteambirdsLauncher/launcher.json", "BAD-SETTINGS");
                Add(zip, "SteambirdsLauncher/lang/pt-BR.json", "NEW-LANG");
                Add(zip, "SteambirdsLauncher/plugin/QuieterPlugin.dll", "NEW-PLUGIN");
                Add(zip, "SteambirdsLauncher/../../outside.txt", "ESCAPED");
            }

            ApplyZip(zipPath, install, null);

            Expect(Read(install, "launcher.json") == "KEEP-SETTINGS", "settings were replaced");
            Expect(Read(install, "server\\accounts\\a\\account.json") == "KEEP-ACCOUNT", "an account was replaced");
            Expect(Read(install, "server\\maps\\mine.json") == "KEEP-MAP", "a map was replaced");
            Expect(!File.Exists(Path.Combine(install, "server", "maps", "fromzip.json")), "a map from the zip was created next to the server");
            Expect(Read(install, "server\\maps\\README.md") == "NEW-README", "the map README was not updated");
            Expect(Read(install, "server\\progression.json") == "KEEP-PROGRESSION", "progression.json was replaced");
            Expect(Read(install, "server\\dungeons.json") == "KEEP-DUNGEONS", "dungeons.json was replaced");
            Expect(Read(install, "server\\enemies.json") == "KEEP-ENEMIES", "enemies.json was replaced");
            Expect(Read(install, "server\\items.json") == "KEEP-ITEMS", "items.json was replaced");
            Expect(Read(install, "server\\network.json") == "KEEP-NETWORK", "network.json was replaced");
            Expect(Read(install, "server\\world.json") == "KEEP-WORLD", "world.json was replaced");
            Expect(Read(install, "server\\crafting.json") == "KEEP-CRAFTING", "crafting.json was replaced");
            Expect(Read(install, "server\\stores.json") == "KEEP-STORES", "stores.json was replaced");
            Expect(Read(install, "server\\quests.json") == "KEEP-QUESTS", "quests.json was replaced");
            Expect(Read(install, "server\\social.json") == "KEEP-SOCIAL", "social.json was replaced");
            Expect(Read(install, "server\\unit-origins.json") == "KEEP-ORIGINS", "unit-origins.json was replaced");
            Expect(Read(install, "server\\procedural_dungeons\\dungeon_bomb\\_dungeonhost.json") == "KEEP-HOST", "a host file was replaced");
            Expect(Read(install, "server\\procedural_dungeons\\dungeon_bomb\\rooms\\my_room.json") == "KEEP-ROOM", "a room was replaced");
            Expect(!File.Exists(Path.Combine(install, "server", "procedural_dungeons", "dungeon_bomb", "rooms", "fromzip.json")), "a room from the zip was created");
            Expect(Read(install, "server\\ai\\brains\\dungeons\\bomb\\my_ai.json") == "KEEP-AI", "an AI was replaced");
            Expect(!File.Exists(Path.Combine(install, "server", "ai", "brains", "fromzip.json")), "an AI from the zip was created");
            Expect(Read(install, "server\\ai\\formations\\world\\my_formation.json") == "KEEP-FORMATION", "a formation was replaced");
            Expect(Read(install, "server\\appsettings.json") == "NEW-APP", "appsettings was not updated");
            Expect(Read(install, "server\\defaults\\maps\\old.json") == "NEW-DEFAULT", "a default was not updated");
            Expect(Read(install, "server\\defaults\\maps\\added.json") == "ADDED", "a new default was not added");
            Expect(Read(install, "server\\defaults\\procedural_dungeons\\dungeon_bomb\\_dungeonhost.json") == "NEW-DEFAULT-HOST", "a default host file was not updated");
            Expect(Read(install, "SteambirdsLauncher.exe") == "NEW-LAUNCHER", "the launcher exe was not updated");
            Expect(Read(install, "server\\SteambirdsServer.exe") == "NEW-SERVER", "the server exe was not updated");
            Expect(Read(install, "lang\\pt-BR.json") == "NEW-LANG", "the language was not updated");
            Expect(Read(install, "plugin\\QuieterPlugin.dll") == "NEW-PLUGIN", "the plugin was not updated");
            Expect(!File.Exists(Path.Combine(root, "outside.txt")), "a file was written outside the install");
            Expect(!Directory.EnumerateFiles(install, "*.update-new", SearchOption.AllDirectories).Any(), "a temp file was left behind");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* the asserts already ran */ }
        }

        Console.WriteLine("self-update selftest ok");
    }

    private static CheckResult ReadRelease(JsonElement root)
    {
        string tag = root.TryGetProperty("tag_name", out JsonElement tagValue) ? tagValue.GetString() ?? "" : "";
        string page = root.TryGetProperty("html_url", out JsonElement pageValue) ? pageValue.GetString() ?? "" : "";
        if (page.Length == 0) page = LauncherInfo.ReleasesUrl;
        string body = root.TryGetProperty("body", out JsonElement bodyValue) ? bodyValue.GetString() ?? "" : "";
        if (body.Length > 80000) body = body[..80000];
        if (!root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
            return CheckResult.Failed(L.T("The latest release has no Windows launcher zip."));

        Release? found = null;
        foreach (JsonElement asset in assets.EnumerateArray())
        {
            string name = asset.TryGetProperty("name", out JsonElement nameValue) ? nameValue.GetString() ?? "" : "";
            if (!name.StartsWith("SteambirdsLauncher-", StringComparison.OrdinalIgnoreCase) ||
                !name.EndsWith("-win-x64.zip", StringComparison.OrdinalIgnoreCase)) continue;
            string url = asset.TryGetProperty("browser_download_url", out JsonElement urlValue) ? urlValue.GetString() ?? "" : "";
            if (!IsTrusted(UriOf(url))) continue;
            long size = asset.TryGetProperty("size", out JsonElement sizeValue) && sizeValue.TryGetInt64(out long bytes) ? bytes : 0;
            string digest = asset.TryGetProperty("digest", out JsonElement digestValue) ? digestValue.GetString() ?? "" : "";
            var release = new Release
            {
                Version = tag.Trim().TrimStart('v', 'V'),
                PageUrl = page,
                DownloadUrl = url,
                Size = size,
                Sha256 = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest["sha256:".Length..].Trim().ToLowerInvariant() : "",
                Body = body
            };
            found = release;
            if (tag.Length > 0 && name.Contains(tag.TrimStart('v', 'V'), StringComparison.OrdinalIgnoreCase)) break;
        }
        if (found == null) return CheckResult.Failed(L.T("The latest release has no Windows launcher zip."));
        if (!TryParseVersion(found.Version, out _))
            return new CheckResult { Release = found, Error = L.F("The latest release is {0}, and this launcher could not compare that version.", found.Version) };
        return new CheckResult { Release = found, UpdateAvailable = IsNewer(found.Version, LauncherInfo.Version) };
    }

    private static async Task<bool> CachedZipIsGood(string dest, Release release, IProgress<string>? progress, CancellationToken cancel)
    {
        if (!File.Exists(dest) || release.Sha256.Length == 0) return false;
        progress?.Report(L.T("Checking the download..."));
        string got = await Task.Run(() => HashFile(dest), cancel).ConfigureAwait(false);
        if (!string.Equals(got, release.Sha256, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            AssertLauncherZip(dest);
            return true;
        }
        catch
        {
            try { File.Delete(dest); } catch { /* download it again */ }
            return false;
        }
    }

    private static void AssertLauncherZip(string zipPath)
    {
        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        string root = PackageRoot(zip);
        bool server = zip.Entries.Any(e => e.FullName.Replace('\\', '/').Equals(root + "server/SteambirdsServer.exe", StringComparison.OrdinalIgnoreCase));
        if (!server) throw new InvalidDataException(L.T("The downloaded file is not a launcher release."));
    }

    private static string PackageRoot(ZipArchive zip)
    {
        ZipArchiveEntry? exe = zip.Entries
            .Where(e => Path.GetFileName(e.FullName.Replace('\\', '/')).Equals("SteambirdsLauncher.exe", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.FullName.Count(c => c == '/' || c == '\\'))
            .FirstOrDefault();
        if (exe == null) throw new InvalidDataException(L.T("The downloaded file is not a launcher release."));
        string name = exe.FullName.Replace('\\', '/');
        int slash = name.LastIndexOf('/');
        return slash < 0 ? "" : name[..(slash + 1)];
    }

    private static void ReplaceFile(string source, string dest)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                if (!File.Exists(dest))
                {
                    File.Move(source, dest);
                    return;
                }
                FileAttributes attrs = File.GetAttributes(dest);
                if ((attrs & FileAttributes.ReadOnly) != 0) File.SetAttributes(dest, attrs & ~FileAttributes.ReadOnly);
                File.Move(dest, dest + ".update-old", overwrite: true);
                try
                {
                    File.Move(source, dest);
                }
                catch
                {
                    if (!File.Exists(dest) && File.Exists(dest + ".update-old")) File.Move(dest + ".update-old", dest, overwrite: true);
                    throw;
                }
                try { File.Delete(dest + ".update-old"); } catch { /* the new file is already in place */ }
                return;
            }
            catch (IOException) when (attempt < 20)
            {
                Thread.Sleep(500);
            }
        }
    }

    private static int Rank(string relative) =>
        relative.Equals("SteambirdsLauncher.exe", StringComparison.OrdinalIgnoreCase) ? 2 :
        relative.Replace('\\', '/').Equals("server/SteambirdsServer.exe", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

    private static bool WaitForExit(int pid, TimeSpan timeout)
    {
        try
        {
            using Process process = Process.GetProcessById(pid);
            return process.WaitForExit((int)timeout.TotalMilliseconds);
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    // data: the data folder the launcher was started with ("" = none), so it opens on the same files after the update.
    private static void StartLauncher(string install, string data)
    {
        string exe = Path.Combine(install, "SteambirdsLauncher.exe");
        var start = new ProcessStartInfo(exe) { WorkingDirectory = install, UseShellExecute = true };
        if (data.Length > 0)
        {
            start.ArgumentList.Add(SteambirdsShared.DataRoot.OptionName);
            start.ArgumentList.Add(data);
        }
        Process.Start(start);
    }

    private static string ReadLanguage(string launcherJson)
    {
        try
        {
            if (!File.Exists(launcherJson)) return L.English;
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(launcherJson));
            if (document.RootElement.TryGetProperty("language", out JsonElement language) && language.ValueKind == JsonValueKind.String)
                return language.GetString() ?? L.English;
        }
        catch
        {
            // English, which needs no file.
        }
        return L.English;
    }

    private static void CopyShared(string source, string dest)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var output = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.Read);
        input.CopyTo(output);
    }

    private static void NeedFreeSpace(string folder, long bytes)
    {
        try
        {
            string? root = Path.GetPathRoot(Path.GetFullPath(folder));
            if (string.IsNullOrEmpty(root)) return;
            var drive = new DriveInfo(root);
            if (drive.IsReady && drive.AvailableFreeSpace < bytes)
                throw new IOException(L.T("There is not enough free disk space for the download."));
        }
        catch (IOException)
        {
            throw;
        }
        catch
        {
            // A drive that cannot be asked does not block the download; the copy fails on its own if the disk is full.
        }
    }

    private static string HashFile(string path)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var input = File.OpenRead(path);
        var buffer = new byte[81920];
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0) sha.AppendData(buffer.AsSpan(0, read));
        return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }

    private static bool TryParseVersion(string text, out Version? version)
    {
        version = null;
        text = text.Trim();
        if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase)) text = text[1..];
        int cut = 0;
        while (cut < text.Length && (char.IsDigit(text[cut]) || text[cut] == '.')) cut++;
        return cut > 0 && Version.TryParse(text[..cut], out version);
    }

    private static string SafeVersion(string version)
    {
        var chars = version.Trim().Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '-').ToArray();
        string safe = new string(chars).Trim('-');
        return safe.Length == 0 ? "release" : safe;
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024 * 1024) return Math.Max(1, bytes / 1024) + " KB";
        return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
    }

    private static bool IsTrusted(Uri? uri)
    {
        if (uri == null || uri.Scheme != "https") return false;
        string host = uri.IdnHost;
        return host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }

    private static Uri? UriOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ? uri : null;

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient(new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5
        })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SteambirdsAllianceRevive/" + LauncherInfo.Version);
        return http;
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Write(string install, string relative, string text)
    {
        string path = Path.Combine(install, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static string Read(string install, string relative) => File.ReadAllText(Path.Combine(install, relative));

    private static void Add(ZipArchive zip, string name, string text)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open());
        writer.Write(text);
    }

    private sealed class ApplyRequest
    {
        public string Zip { get; set; } = "";
        public string Install { get; set; } = "";
        public string Data { get; set; } = "";
        public int Pid { get; set; }
    }
}
