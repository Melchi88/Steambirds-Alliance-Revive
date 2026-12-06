using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SteambirdsLauncher.Core;

// Moving an account to another host (checklist 12, "Accounts between different hosts").
//
// Every host keeps its own accounts in server\accounts\<key>\ (key = steam_<SteamID64>), so a player who joins another host starts
// from nothing there. A transfer is a file: the host of the old server exports the account to a ".sbaccount" file (a zip with a small
// manifest and the account's own files), the player hands it to the host of the new server, who imports it while their server is
// stopped. The key is the Steam ID, so the player is recognized at their next login without anything else.
//
// What travels: account.json (pilot, planes, finished dungeons), inventory.json, acceptances.json and store.json (what the account
// bought). What stays behind: social.json (friends and flocks belong to the host's own players and flocks) and login.json (the password
// hash of a username and password account: it is a secret of that host; the new host gives a password with /passwd).
// The file is trusted like the accounts folder itself: the importer checks the shape, the names and the sizes, not whether the
// numbers inside are fair, so a host should only import files from players they know.
public static class AccountTransfer
{
    public const string Extension = ".sbaccount";
    public const string Format = "steambirds-account";
    public const int FormatVersion = 1;

    private const string ManifestName = "transfer.json";
    private const long MaxFileBytes = 8L * 1024 * 1024;
    private const long MaxTotalBytes = 24L * 1024 * 1024;

    // Files of an account folder that go into the package, in this order. account.json has to be there.
    public static readonly string[] CarriedFiles =
    {
        AccountStore.AccountFileName, AccountStore.InventoryFileName, AccountStore.AcceptancesFileName, "store.json"
    };

    private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions { WriteIndented = true };

    // What the package says about itself (shown before the import, so the host sees whose account it is).
    public sealed class Manifest
    {
        public string Format { get; set; } = "";
        public int Version { get; set; }
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public string SteamId { get; set; } = "";
        public string AccountId { get; set; } = "";
        public string SourceServer { get; set; } = "";
        public DateTime ExportedAt { get; set; }
        public int Planes { get; set; }
        public int PilotLevel { get; set; }
    }

    // A package that was read and checked: nothing is written to the accounts folder until Import.
    public sealed class Package
    {
        public string File { get; init; } = "";
        public Manifest Manifest { get; init; } = new Manifest();
        internal Dictionary<string, byte[]> Files { get; init; } = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    }

    public sealed class ImportResult
    {
        public string Key { get; init; } = "";
        public string Folder { get; init; } = "";
        public bool Replaced { get; init; }
        public string Backup { get; init; } = "";
    }

    // ------------------------------------------------------------------ export

    // Writes the account to "destination" (a .sbaccount file). Reading is safe while the server runs, but the server only saves the
    // account now and then: for the newest state export with the server stopped. Returns the files that went in.
    public static List<string> Export(AccountStore.Summary account, string destination, string sourceServer)
    {
        string folder = account.Folder;
        string accountPath = Path.Combine(folder, AccountStore.AccountFileName);
        if (!File.Exists(accountPath)) throw new FileNotFoundException("The account has no " + AccountStore.AccountFileName, accountPath);
        if (!IsSafeKey(account.Key)) throw new InvalidOperationException("The account key '" + account.Key + "' is not a plain folder name");

        AccountFile.Account? data = account.Data ?? AccountFile.Load(accountPath);
        var manifest = new Manifest
        {
            Format = Format,
            Version = FormatVersion,
            Key = account.Key,
            Name = account.Name,
            SteamId = account.SteamId,
            AccountId = data?.AccountId ?? "",
            SourceServer = sourceServer,
            ExportedAt = DateTime.Now,
            Planes = data?.Planes.Count ?? 0,
            PilotLevel = (int)(data?.Pilot?.Level ?? 0)
        };

        string temporary = destination + ".tmp";
        var included = new List<string>();
        try
        {
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                WriteEntry(zip, ManifestName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest, WriteOptions)));
                foreach (string name in CarriedFiles)
                {
                    string path = Path.Combine(folder, name);
                    if (!File.Exists(path)) continue;
                    WriteEntry(zip, name, ReadAllSharedBytes(path));
                    included.Add(name);
                }
            }
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        return included;
    }

    private static void WriteEntry(ZipArchive zip, string name, byte[] bytes)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using Stream stream = entry.Open();
        stream.Write(bytes, 0, bytes.Length);
    }

    private static byte[] ReadAllSharedBytes(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    // ------------------------------------------------------------------ import

    // Reads and checks a package. Throws InvalidDataException with the reason when it is not a package of this project or looks unsafe.
    public static Package Read(string file)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long total = 0;
        try
        {
            using var zip = ZipFile.OpenRead(file);
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                string name = entry.FullName;
                // Only flat names of the list: no folders, no "..", nothing else the server could pick up.
                bool known = name == ManifestName || CarriedFiles.Contains(name, StringComparer.Ordinal);
                if (!known) throw new InvalidDataException(L.F("The package holds a file that does not belong in an account: {0}", name));
                if (entry.Length > MaxFileBytes || (total += entry.Length) > MaxTotalBytes)
                    throw new InvalidDataException(L.T("The package is too big to be an account."));
                // The size in the zip header can lie: the read itself stops at the limit.
                using Stream stream = entry.Open();
                using var memory = new MemoryStream();
                var buffer = new byte[81920];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    memory.Write(buffer, 0, read);
                    if (memory.Length > MaxFileBytes) throw new InvalidDataException(L.T("The package is too big to be an account."));
                }
                files[name] = memory.ToArray();
            }
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new InvalidDataException(L.F("This is not a readable account package: {0}", e.Message));
        }

        if (!files.TryGetValue(ManifestName, out byte[]? manifestBytes)) throw new InvalidDataException(L.T("This is not an account package (no transfer.json)."));
        Manifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<Manifest>(manifestBytes, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new Manifest();
        }
        catch (JsonException e)
        {
            throw new InvalidDataException(L.F("transfer.json cannot be read: {0}", e.Message));
        }
        if (manifest.Format != Format) throw new InvalidDataException(L.T("This is not an account package of this project."));
        if (manifest.Version > FormatVersion)
            throw new InvalidDataException(L.F("The package was made by a newer launcher (format {0}). Update this launcher to import it.", manifest.Version));
        if (!IsSafeKey(manifest.Key)) throw new InvalidDataException(L.F("The account key in the package is not valid: {0}", manifest.Key));
        if (!files.TryGetValue(AccountStore.AccountFileName, out byte[]? accountBytes))
            throw new InvalidDataException(L.T("The package has no account.json."));

        // account.json has to be an account of that key, with an account id (the server and the other accounts refer to it).
        JsonObject account;
        try
        {
            account = JsonNode.Parse(Encoding.UTF8.GetString(accountBytes).TrimStart('﻿'), null, JsoncFile.ParseOptions) as JsonObject
                      ?? throw new InvalidDataException(L.T("account.json in the package is not a JSON object."));
        }
        catch (JsonException e)
        {
            throw new InvalidDataException(L.F("account.json in the package cannot be read: {0}", e.Message));
        }
        string idInFile = TextOf(account, "AccountId");
        if (idInFile.Length == 0) throw new InvalidDataException(L.T("account.json in the package has no AccountId."));
        string keyInFile = TextOf(account, "Key");
        if (keyInFile.Length > 0 && !string.Equals(keyInFile, manifest.Key, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.T("The account key in transfer.json and in account.json do not match."));
        manifest.AccountId = idInFile;

        // The other files have to be JSON objects too.
        foreach (KeyValuePair<string, byte[]> pair in files)
        {
            if (pair.Key == ManifestName || pair.Key == AccountStore.AccountFileName) continue;
            try
            {
                if (JsonNode.Parse(Encoding.UTF8.GetString(pair.Value).TrimStart('﻿'), null, JsoncFile.ParseOptions) is not JsonObject)
                    throw new InvalidDataException(L.F("{0} in the package is not a JSON object.", pair.Key));
            }
            catch (JsonException e)
            {
                throw new InvalidDataException(L.F("{0} in the package cannot be read: {1}", pair.Key, e.Message));
            }
        }
        return new Package { File = file, Manifest = manifest, Files = files };
    }

    private static string TextOf(JsonObject obj, string key) =>
        obj[key] is JsonValue value && value.TryGetValue(out string? text) && text != null ? text : "";

    // The account of this server that already has this key, or null.
    public static AccountStore.Summary? FindExisting(Package package) =>
        AccountStore.List().FirstOrDefault(a => string.Equals(a.Key, package.Manifest.Key, StringComparison.OrdinalIgnoreCase));

    // An account of this server with the same account id under another key (the package would make two accounts of one id), or null.
    public static AccountStore.Summary? FindSameAccountId(Package package) =>
        AccountStore.List().FirstOrDefault(a => a.Data != null && a.Data.AccountId.Length > 0 &&
            string.Equals(a.Data.AccountId, package.Manifest.AccountId, StringComparison.Ordinal) &&
            !string.Equals(a.Key, package.Manifest.Key, StringComparison.OrdinalIgnoreCase));

    // Writes the package into server\accounts\<key>\. An account that already has this key is replaced only with replace = true,
    // and its files go to server\_backup first. The server must be stopped (it keeps the accounts of the players who joined in memory).
    public static ImportResult Import(Package package, bool replace)
    {
        string key = package.Manifest.Key;
        if (!IsSafeKey(key)) throw new InvalidDataException(L.F("The account key in the package is not valid: {0}", key));
        AccountStore.Summary? other = FindSameAccountId(package);
        if (other != null)
            throw new InvalidOperationException(L.F("The account id of the package already belongs to the account {0} of this server. Remove that account first.", other.Name + " (" + other.Key + ")"));

        string accountsRoot = Path.GetFullPath(AccountStore.AccountsFolder);
        string folder = Path.GetFullPath(Path.Combine(accountsRoot, key));
        if (!string.Equals(Path.GetDirectoryName(folder), accountsRoot.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(L.F("{0} is not a folder of server\\accounts", folder));

        bool exists = File.Exists(Path.Combine(folder, AccountStore.AccountFileName));
        if (exists && !replace) throw new InvalidOperationException(L.F("This server already has an account {0}.", key));

        string backup = "";
        if (exists)
        {
            backup = LauncherPaths.NewBackupFolder("account-replaced");
            foreach (string name in CarriedFiles.Concat(new[] { "social.json", "login.json" }))
            {
                string source = Path.Combine(folder, name);
                if (File.Exists(source)) File.Copy(source, Path.Combine(backup, name), overwrite: true);
            }
        }

        Directory.CreateDirectory(folder);
        // The carried files of the old account that the package does not have go away (an old store.json must not outlive the replaced account).
        foreach (string name in CarriedFiles)
        {
            string target = Path.Combine(folder, name);
            if (package.Files.TryGetValue(name, out byte[]? bytes))
            {
                string temporary = target + ".tmp";
                File.WriteAllBytes(temporary, bytes);
                File.Move(temporary, target, overwrite: true);
            }
            else if (File.Exists(target))
            {
                File.Delete(target);
            }
        }
        return new ImportResult { Key = key, Folder = folder, Replaced = exists, Backup = backup };
    }

    // ------------------------------------------------------------------ names

    // The key is a folder name: letters, digits, "_" and "-" only (the server's SteamTicket.Clean).
    public static bool IsSafeKey(string? key)
    {
        if (string.IsNullOrEmpty(key) || key.Length > 80) return false;
        foreach (char c in key)
        {
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
            if (!ok) return false;
        }
        return true;
    }

    // A file name for the package: "<name>-<key>.sbaccount" with the characters Windows does not allow taken out.
    public static string SuggestedFileName(AccountStore.Summary account)
    {
        string name = new string(account.Name.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').ToArray());
        return (name.Length > 0 ? name + "-" : "") + account.Key + Extension;
    }
}
