using SteambirdsShared;

// The "clientInfo" section of world.json: the hints and events the client is told about the open world. The section is merged into the
// game's own info of the world terrain by ClientInfoMerge (registered in WorldServer.Start). It is decoration, so a mistake in it leaves it
// out with a line in the log instead of stopping the world settings from loading.
public static class WorldClientInfo
{
    // The section when it is usable, else null.
    public static ClientInfoFile? Checked(ClientInfoFile? info, Action<string, string> log)
    {
        if (info == null || info.IsEmpty) return null;
        // The world has no named points: a spot is u and v.
        string? problem = ClientInfoMerge.Refusal(info, null);
        if (problem == null) return info;
        log("WORLD", "ERROR in clientInfo of " + WorldSettingsFile.FileName + ": " + problem + " (the hints and events of the world are left out)");
        return null;
    }
}
