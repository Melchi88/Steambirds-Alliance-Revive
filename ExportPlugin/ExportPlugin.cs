using BepInEx;

// Export mode of the Steambirds Game Files tool (STEAMBIRDS_EXPORT): writes the data files of the server, draws the pictures of
// the map editor and closes the game when they are done (GameFilesExport.cs). Without the variable nothing of it exists.
[BepInPlugin("local.steambirds.export", "Steambirds Export", ExportPlugin.Version)]
public class ExportPlugin : BaseUnityPlugin
{
    internal const string Version = "1.46.0";

    private void Awake()
    {
        if (!GameFilesExport.IsRequested()) return;
        GameFilesExport.Log = Logger;
        gameObject.AddComponent<GameFilesExport>();
        Logger.LogInfo("Game files export mode on: " + GameFilesExport.OutputFolder());
    }
}
