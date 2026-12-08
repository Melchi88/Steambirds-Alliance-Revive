using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// Keeps the layout of the editors between sessions in launcher.json (LauncherSettings.EditorLayout): splitter positions,
// folded panels and open sections. Sizes are stored at 96 dpi. Saving waits a moment, so dragging a splitter writes the file once.
internal static class LayoutMemory
{
    private static LauncherSettings? settings;
    private static Action? save;
    private static System.Windows.Forms.Timer? timer;

    // Called once by the main window.
    public static void Attach(LauncherSettings launcherSettings, Action saveSettings)
    {
        settings = launcherSettings;
        save = saveSettings;
    }

    public static bool TryGet(string key, out int value)
    {
        value = 0;
        return settings != null && settings.EditorLayout.TryGetValue(key, out value);
    }

    public static int Get(string key, int fallback) => TryGet(key, out int value) ? value : fallback;

    public static void Set(string key, int value)
    {
        if (settings == null) return;
        if (settings.EditorLayout.TryGetValue(key, out int old) && old == value) return;
        settings.EditorLayout[key] = value;
        SaveSoon();
    }

    public static bool Flag(string key, bool fallback) => TryGet(key, out int value) ? value != 0 : fallback;

    public static void SetFlag(string key, bool value) => Set(key, value ? 1 : 0);

    private static void SaveSoon()
    {
        if (save == null) return;
        if (timer == null)
        {
            timer = new System.Windows.Forms.Timer { Interval = 900 };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                save?.Invoke();
            };
        }
        timer.Stop();
        timer.Start();
    }

    // Restores the splitter of this split when it first gets its real size, and keeps it when the user drags it. fromEnd: the
    // second panel keeps its size (a bottom panel, a right column), so the distance is kept from the far edge.
    public static void Bind(SplitContainer split, string key, int defaultSize, bool fromEnd = false) => Bind(split, key, () => defaultSize, fromEnd);

    // The same, with a default worked out when the split first has its size (a share of the width, in logical pixels).
    public static void Bind(SplitContainer split, string key, Func<int> defaultSize, bool fromEnd = false)
    {
        bool restored = false;
        bool dragging = false;
        int Total() => split.Orientation == Orientation.Vertical ? split.Width : split.Height;
        void Restore()
        {
            if (restored || Total() <= split.Panel1MinSize + split.Panel2MinSize + split.SplitterWidth) return;
            restored = true;
            int stored = TryGet(key, out int kept) ? kept : defaultSize();
            int size = split.LogicalToDeviceUnits(stored);
            int distance = fromEnd ? Total() - split.SplitterWidth - size : size;
            Apply(split, distance);
        }
        split.HandleCreated += (_, _) => Restore();
        split.SizeChanged += (_, _) =>
        {
            Restore();
            if (restored) Fit(split);
        };
        split.SplitterMoving += (_, _) => dragging = true;
        split.SplitterMoved += (_, _) =>
        {
            if (!dragging || !restored) return;
            dragging = false;
            int distance = fromEnd ? Total() - split.SplitterWidth - split.SplitterDistance : split.SplitterDistance;
            Set(key, (int)Math.Round(distance * 96.0 / split.DeviceDpi));
        };
        Restore();
    }

    // Sets a splitter inside the limits the two panels allow.
    public static void Apply(SplitContainer split, int distance)
    {
        int total = split.Orientation == Orientation.Vertical ? split.Width : split.Height;
        int max = total - split.Panel2MinSize - split.SplitterWidth;
        if (max < split.Panel1MinSize) return;
        int value = Math.Clamp(distance, split.Panel1MinSize, max);
        if (split.SplitterDistance != value) split.SplitterDistance = value;
    }

    // A split with a fixed panel that gets smaller than the other panel's minimum plus the fixed panel keeps the fixed panel at
    // its old size, past the edge of the split (a maximized window made 1366 wide cut the simulator column). The splitter is set
    // again, which gives the fixed panel the room that is left. The setter ignores the value it already has, hence the step aside.
    private static void Fit(SplitContainer split)
    {
        bool vertical = split.Orientation == Orientation.Vertical;
        int total = vertical ? split.Width : split.Height;
        int used = vertical ? split.Panel1.Width + split.SplitterWidth + split.Panel2.Width
                            : split.Panel1.Height + split.SplitterWidth + split.Panel2.Height;
        if (split.FixedPanel == FixedPanel.None || used <= total) return;
        int max = total - split.Panel2MinSize - split.SplitterWidth;
        if (max <= split.Panel1MinSize) return;
        int value = Math.Clamp(split.SplitterDistance, split.Panel1MinSize, max);
        split.SplitterDistance = value < max ? value + 1 : value - 1;
        split.SplitterDistance = value;
    }
}

// Preferences of the Enemy AI and Formation editors that both tabs and Settings > General share.
internal static class EditorPrefs
{
    private static LauncherSettings? settings;
    private static Action? save;

    public static void Attach(LauncherSettings launcherSettings, Action saveSettings)
    {
        settings = launcherSettings;
        save = saveSettings;
    }

    // The fields a choice does not read are hidden (true) or gray (false).
    public static bool HideUnreadFields
    {
        get => settings?.HideUnreadFields ?? true;
        set
        {
            if (settings == null || settings.HideUnreadFields == value) return;
            settings.HideUnreadFields = value;
            save?.Invoke();
            HideUnreadFieldsChanged?.Invoke();
        }
    }

    public static event Action? HideUnreadFieldsChanged;
}
