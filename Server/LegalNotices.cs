// The texts the game asks a new pilot to accept (the EULA and the privacy policy, "legal" of the configBinary).
//
// Normally the client shows them over the Nexus until the pilot signs, and the signature is kept in the account
// (acceptances.json). Two cases sign them for the pilot, so nothing covers the screen:
//   - map test mode (MapTest.cs), whose accounts are throwaway;
//   - the server that SteambirdsGameFiles.exe starts for the export (environment variable STEAMBIRDS_ACCEPT_LEGAL = 1): the
//     game opens only to give its files and, on a PC that never ran it, the screen would hold the export back.
// Same record the client's own acceptance makes.
public static class LegalNotices
{
    public const string AcceptEnvironmentVariable = "STEAMBIRDS_ACCEPT_LEGAL";

    private static readonly Dictionary<string, int> KnownTextHashes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["eula"] = -751434507,
        ["privacy_policy"] = 1877113321
    };

    // True when the server was started to sign the texts for every pilot who logs in.
    public static bool AutoAccept { get; } = Environment.GetEnvironmentVariable(AcceptEnvironmentVariable) == "1";

    // Signs every text the account has not signed yet (the current account of Accounts.Use).
    public static void AcceptAll(Action<string, string> log, string tag)
    {
        var ids = new List<string>();
        foreach (ConfigNode notice in ConfigBinary.Get("legal").Items)
        {
            string id = notice["id"].AsString("");
            if (id.Length > 0) ids.Add(id);
        }
        if (ids.Count == 0) ids.AddRange(KnownTextHashes.Keys);

        Dictionary<string, LegalAcceptance> done = Accounts.Acceptances();
        foreach (string id in ids)
        {
            if (done.ContainsKey(id)) continue;
            Accounts.RecordAcceptance(id, new LegalAcceptance
            {
                Ticks = DateTime.UtcNow.Ticks,
                TextHash = KnownTextHashes.TryGetValue(id, out int hash) ? hash : 0,
                Locale = "en-US",
                BuildVersion = DungeonCatalog.GameVersion,
                BuildCommit = "9ffa6596f98f018b069d06ed359c5f8202a7a61d"
            });
            log(tag, "'" + id + "' accepted for " + Accounts.Name + " (this server signs the legal texts)");
        }
    }
}
