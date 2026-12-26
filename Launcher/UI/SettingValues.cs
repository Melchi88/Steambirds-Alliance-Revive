using System.Globalization;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// What a "hide this setting while..." rule of a settings page can read (SettingsPage.HideWhen): the value of a key as it stands on the page
// now, unsaved edits included, and for a key the page does not show, as it is in the file on disk. A key that cannot be found gives the
// fallback the rule passes, so a rule never hides or shows anything because a file is missing.
internal sealed class SettingValues
{
    private static readonly Dictionary<string, (DateTime Stamp, Dictionary<string, string> Raw)> files =
        new Dictionary<string, (DateTime, Dictionary<string, string>)>(StringComparer.OrdinalIgnoreCase);

    private readonly Func<string, string, string?> onScreen;

    public SettingValues(Func<string, string, string?> onScreen)
    {
        this.onScreen = onScreen;
    }

    // The JSON text of the value ("true", "0.5", "\"down\""), or null.
    public string? Raw(string key, string fileName)
    {
        string? shown = onScreen(key, fileName);
        if (shown != null) return shown;
        string path = LauncherPaths.ServerFile(fileName);
        try
        {
            if (!File.Exists(path)) return null;
            DateTime stamp = File.GetLastWriteTimeUtc(path);
            if (!files.TryGetValue(path, out var known) || known.Stamp != stamp)
            {
                var raw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (JsoncProperty property in JsoncFile.ReadTopLevel(TextFiles.ReadKeepingBom(path, out _)))
                    raw[property.Key] = property.RawValue.Trim();
                known = (stamp, raw);
                files[path] = known;
            }
            return known.Raw.TryGetValue(key, out string? value) ? value : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public bool Bool(string key, string fileName, bool fallback)
    {
        return Raw(key, fileName) switch
        {
            "true" => true,
            "false" => false,
            _ => fallback
        };
    }

    public double Number(string key, string fileName, double fallback)
    {
        string? raw = Raw(key, fileName);
        return raw != null && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : fallback;
    }

    public string Text(string key, string fileName, string fallback)
    {
        string? raw = Raw(key, fileName);
        return raw == null ? fallback : JsoncFile.ReadStringValue(raw) ?? fallback;
    }
}
