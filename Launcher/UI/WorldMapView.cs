using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// What the picture draws on top of the map to show the effect of the settings of world.json (Server > Open world > Map).
[Flags]
internal enum WorldMapOverlays
{
    None = 0,
    SafeZone = 1,   // the circle around the spawn where no spawn site is placed (spawn.safeZoneRadius)
    Sites = 2,      // the places enemy groups spawn (the server's own list, saved with the map)
    Reach = 4,      // around the mouse: how far a plane there creates, wakes, shows and removes enemies (enemies.*Radius)
    Edge = 8,       // the edge of the world (edgeMode, edgeMargin)
    Carriers = 16,  // where a dungeon carrier can appear (carriers.minDistance and maxDistance from the spawn)
    ArenaSafe = 32  // around each boss arena: no ordinary spawn site closer than bossArenaSafeZone to its sides
}

// The picture of the open world with the players and carriers on it. Hovering a player (or a carrier) shows its data; hovering the
// map shows the coordinates and the region under the mouse. Clicking a player selects it (the list of the page follows).
internal sealed class WorldMapView : Control
{
    private const int PictureSize = 720;
    private const float EdgeSpace = 14f;
    private const float HitRadius = 11f;

    private WorldMapData? map;
    private WorldLiveData? live;
    private Bitmap? picture;
    private Color[] legendColors = Array.Empty<Color>();
    private Point mouse = new Point(-1, -1);

    public string Message { get; set; } = "";

    // The drawings of the settings on top of the map, and the settings they draw (read from world.json by the page).
    public WorldMapOverlays Overlays { get; set; }
    public WorldOverlaySettings Settings { get; set; } = new WorldOverlaySettings();
    public string? SelectedPlayer { get; set; }
    public event Action<string?>? PlayerClicked;

    // The corner key draws these numbers in the accent color while the matching field is not saved yet.
    public bool SafeUnsaved { get; set; }
    public bool ReachUnsaved { get; set; }
    public bool EdgeUnsaved { get; set; }
    public bool CarriersUnsaved { get; set; }
    public bool ArenaSafeUnsaved { get; set; }

    // A preview built with the server closed: the picture is not world-map.json.
    public bool ShowPreview { get; set; }

    // Where the reach circles sit. Null until the pointer has been inside the world: the spawn, until then.
    private PointF? heldReach;
    private bool reachFollows;

    public WorldMapView()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        MinimumSize = new Size(260, 260);
    }

    // ------------------------------------------------------------------ colors

    public static Color ColorOf(WorldMapData.LegendEntry entry)
    {
        // Each zone of the game's world map has its own color (like the map the Sergeant shows in the tutorial).
        Color? zone = entry.Name switch
        {
            "beach" => Color.FromArgb(214, 160, 96),          // Ruined City
            "lowlands" => Color.FromArgb(82, 160, 104),       // Mecha Hunting Grounds
            "lowlands2" => Color.FromArgb(104, 94, 62),       // Local Guard Post
            "lowlands3" => Color.FromArgb(146, 84, 152),      // Poison Farms
            "midlands" => Color.FromArgb(214, 186, 116),      // Dog Base
            "midlands2" => Color.FromArgb(98, 78, 62),        // Graveyard
            "midlands3" => Color.FromArgb(84, 172, 172),      // Fishing Zone
            "highlands" => Color.FromArgb(84, 64, 116),       // Robot Factory
            "highlands2" => Color.FromArgb(196, 124, 136),    // Hospital Area
            "highlands3" => Color.FromArgb(172, 112, 92),     // Egyptian Dig
            "mountains" => Color.FromArgb(204, 176, 176),     // Noble Estates
            "highmountains" => Color.FromArgb(236, 236, 246), // Imperial Palace
            _ => null
        };
        if (zone.HasValue) return zone.Value;
        Color baseColor = entry.Base switch
        {
            "water" => Color.FromArgb(24, 64, 112),
            "canyon" => Color.FromArgb(84, 70, 58),
            "beach" => Color.FromArgb(226, 203, 144),
            "lowlands" => Color.FromArgb(104, 168, 88),
            "midlands" => Color.FromArgb(176, 166, 76),
            "highlands" => Color.FromArgb(150, 104, 160),
            "mountains" => Color.FromArgb(128, 130, 138),
            "highmountains" => Color.FromArgb(236, 238, 246),
            _ => Color.Gray
        };
        // The variants of a region (lowlands, lowlands2, lowlands3) are told apart by their brightness.
        float factor = entry.Variant == 2 ? 1.14f : entry.Variant == 3 ? 0.84f : 1f;
        return Color.FromArgb(Math.Min(255, (int)(baseColor.R * factor)), Math.Min(255, (int)(baseColor.G * factor)), Math.Min(255, (int)(baseColor.B * factor)));
    }

    private static readonly Color[] PlayerColors =
    {
        Color.FromArgb(255, 80, 80), Color.FromArgb(255, 200, 40), Color.FromArgb(60, 220, 120), Color.FromArgb(70, 170, 255),
        Color.FromArgb(230, 100, 255), Color.FromArgb(255, 140, 40), Color.FromArgb(40, 230, 220), Color.FromArgb(240, 240, 240)
    };

    public static Color ColorOfPlayer(string name)
    {
        int hash = 17;
        foreach (char c in name) hash = hash * 31 + c;
        return PlayerColors[(hash & 0x7fffffff) % PlayerColors.Length];
    }

    // ------------------------------------------------------------------ data

    public void SetMap(WorldMapData? data)
    {
        map = data;
        picture?.Dispose();
        picture = null;
        if (data != null)
        {
            legendColors = data.Legend.Select(ColorOf).ToArray();
            picture = BuildPicture(data);
        }
        Invalidate();
    }

    public void SetLive(WorldLiveData? data)
    {
        live = data;
        Invalidate();
    }

    // One pixel of the picture = 2 * radius / PictureSize units; the cell of each pixel comes from the same formulas as the server's Ground.cs.
    private Bitmap BuildPicture(WorldMapData data)
    {
        var pixels = new int[PictureSize * PictureSize];
        float units = 2f * data.Radius / PictureSize;
        for (int py = 0; py < PictureSize; py++)
        {
            for (int px = 0; px < PictureSize; px++)
            {
                float x = (px + 0.5f - PictureSize / 2f) * units;
                float y = (PictureSize / 2f - (py + 0.5f)) * units;
                if (x * x + y * y > data.Radius * data.Radius) continue;
                int code = data.CodeAt(x, y);
                if (code < 0 || code >= legendColors.Length) continue;
                pixels[py * PictureSize + px] = legendColors[code].ToArgb();
            }
        }
        var bitmap = new Bitmap(PictureSize, PictureSize, PixelFormat.Format32bppArgb);
        BitmapData bits = bitmap.LockBits(new Rectangle(0, 0, PictureSize, PictureSize), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length);
        bitmap.UnlockBits(bits);
        return bitmap;
    }

    // ------------------------------------------------------------------ coordinates

    private RectangleF MapRect()
    {
        float side = Math.Max(50f, Math.Min(ClientSize.Width, ClientSize.Height) - 2f * EdgeSpace);
        return new RectangleF((ClientSize.Width - side) / 2f, (ClientSize.Height - side) / 2f, side, side);
    }

    private PointF ToScreen(float x, float y, RectangleF rect)
    {
        float diameter = 2f * (map?.Radius ?? 650f);
        return new PointF(rect.X + (x / diameter + 0.5f) * rect.Width, rect.Y + (0.5f - y / diameter) * rect.Height);
    }

    private PointF ToWorld(PointF screen, RectangleF rect)
    {
        float diameter = 2f * (map?.Radius ?? 650f);
        return new PointF((((screen.X - rect.X) / rect.Width) - 0.5f) * diameter, (0.5f - ((screen.Y - rect.Y) / rect.Height)) * diameter);
    }

    // ------------------------------------------------------------------ mouse

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        mouse = e.Location;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        mouse = new Point(-1, -1);
        Invalidate();
    }

    // Right click on the map (a point inside the world): the page opens its menu there (spawn a boss, a dungeon carrier).
    public event Action<PointF, Point>? MapRightClicked;

    // A cross where the menu was opened, until the menu closes (null = none).
    private PointF? marked;

    public void Mark(PointF? world)
    {
        marked = world;
        Invalidate();
    }

    // The legend entry (region, water or canyon) under a world position; null outside the world.
    public WorldMapData.LegendEntry? EntryAt(float x, float y)
    {
        if (map == null) return null;
        int code = map.CodeAt(x, y);
        return code >= 0 && code < map.Legend.Count ? map.Legend[code] : null;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Right || map == null) return;
        PointF world = ToWorld(e.Location, MapRect());
        if (world.X * world.X + world.Y * world.Y > map.Radius * map.Radius) return;
        MapRightClicked?.Invoke(world, e.Location);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || map == null) return;
        WorldLiveData.PlayerInfo? player = PlayerAt(e.Location, MapRect());
        SelectedPlayer = player?.Name;
        PlayerClicked?.Invoke(SelectedPlayer);
        Invalidate();
    }

    private WorldLiveData.PlayerInfo? PlayerAt(PointF where, RectangleF rect)
    {
        if (live == null) return null;
        WorldLiveData.PlayerInfo? best = null;
        float bestDistance = HitRadius * HitRadius;
        foreach (WorldLiveData.PlayerInfo p in live.Players)
        {
            if (!p.X.HasValue || !p.Y.HasValue) continue;
            PointF s = ToScreen(p.X.Value, p.Y.Value, rect);
            float d = (s.X - where.X) * (s.X - where.X) + (s.Y - where.Y) * (s.Y - where.Y);
            if (d <= bestDistance)
            {
                bestDistance = d;
                best = p;
            }
        }
        return best;
    }

    private WorldLiveData.CarrierInfo? CarrierAt(PointF where, RectangleF rect)
    {
        if (live == null) return null;
        foreach (WorldLiveData.CarrierInfo c in live.Carriers)
        {
            PointF s = ToScreen(c.X, c.Y, rect);
            if ((s.X - where.X) * (s.X - where.X) + (s.Y - where.Y) * (s.Y - where.Y) <= HitRadius * HitRadius) return c;
        }
        return null;
    }

    // ------------------------------------------------------------------ painting

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Theme.Palette palette = Theme.P;
        g.Clear(palette.Input);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        if (map == null || picture == null)
        {
            using var brush = new SolidBrush(palette.Muted);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(Message, Font, brush, new RectangleF(10, 10, Width - 20, Height - 20), format);
            return;
        }

        RectangleF rect = MapRect();
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.DrawImage(picture, rect);
        using (var rim = new Pen(Color.FromArgb(150, palette.Border), 1.5f)) g.DrawEllipse(rim, rect);

        DrawOverlays(g, rect);

        // The spawn point.
        PointF spawn = ToScreen(map.Spawn.X, map.Spawn.Y, rect);
        using (var spawnPen = new Pen(Color.White, 2f))
        {
            g.DrawLine(spawnPen, spawn.X - 6, spawn.Y, spawn.X + 6, spawn.Y);
            g.DrawLine(spawnPen, spawn.X, spawn.Y - 6, spawn.X, spawn.Y + 6);
        }

        foreach (WorldMapData.ArenaEntry arena in map.Arenas) DrawArena(g, arena, rect);

        if (live != null && live.Active)
        {
            foreach (WorldLiveData.CarrierInfo carrier in live.Carriers) DrawCarrier(g, carrier, rect);
            foreach (WorldLiveData.PlayerInfo player in live.Players) DrawPlayer(g, player, rect);
        }

        if (marked.HasValue)
        {
            PointF at = ToScreen(marked.Value.X, marked.Value.Y, rect);
            using var shadow = new Pen(Color.FromArgb(220, 0, 0, 0), 4f);
            using var cross = new Pen(Color.FromArgb(255, 242, 98, 42), 2f);
            foreach (Pen pen in new[] { shadow, cross })
            {
                g.DrawLine(pen, at.X - 7, at.Y - 7, at.X + 7, at.Y + 7);
                g.DrawLine(pen, at.X - 7, at.Y + 7, at.X + 7, at.Y - 7);
            }
        }

        if (!reachFollows) DrawHeldMark(g, rect);
        if (mouse.X >= 0) DrawHover(g, rect, palette);
        DrawKey(g, palette);
        DrawPreviewBadge(g, palette);
    }

    // The reach circles stay on the last point inside the world once the pointer leaves, so a number changed in the
    // form beside the map is still on the picture. Before the pointer has entered, that point is the spawn.
    private PointF ReachAnchor(RectangleF rect)
    {
        if (mouse.X >= 0 && MouseInWorld(rect, out PointF where))
        {
            heldReach = where;
            reachFollows = true;
            return where;
        }
        reachFollows = false;
        return heldReach ?? new PointF(Settings.SpawnX, Settings.SpawnY);
    }

    private void DrawHeldMark(Graphics g, RectangleF rect)
    {
        PointF at = ToScreen((heldReach ?? new PointF(Settings.SpawnX, Settings.SpawnY)).X,
            (heldReach ?? new PointF(Settings.SpawnX, Settings.SpawnY)).Y, rect);
        using var pen = new Pen(SpawnReachLine, 1.5f);
        g.DrawLine(pen, at.X - 5, at.Y, at.X + 5, at.Y);
        g.DrawLine(pen, at.X, at.Y - 5, at.X, at.Y + 5);
    }

    // The four circles, in a corner of the square (outside the world as far as the corner allows), with the number
    // that is on the form. An unsaved number is the accent color.
    private void DrawKey(Graphics g, Theme.Palette palette)
    {
        WorldOverlaySettings settings = Settings;
        string edge = settings.EdgeMode switch
        {
            "none" => L.T("Edge off"),
            "nexus" => L.F("Edge nexus, {0}", settings.EdgeNexusDistance.ToString("0")),
            _ => L.F("Edge {0}, {1}", settings.EdgeMode, settings.EdgeMargin.ToString("0"))
        };
        string carriers = !settings.CarriersEnabled
            ? L.T("Carriers off")
            : settings.CarriersFromKillsOnly
                ? L.T("Carriers from kills")
                : L.F("Carriers {0}–{1}", settings.CarrierMinDistance.ToString("0"), settings.CarrierMaxDistance.ToString("0"));
        (string Text, Color? Swatch, bool Unsaved)[] rows =
        {
            (L.F("Safe zone {0}", settings.SafeZoneRadius.ToString("0")), Color.FromArgb(255, 90, 90), SafeUnsaved),
            (L.F("Reach {0}", settings.SpawnRadius.ToString("0")), SpawnReachLine, ReachUnsaved),
            (reachFollows ? L.T("At the pointer") : L.T("At the last point"), null, false),
            (edge, Color.FromArgb(255, 120, 40), EdgeUnsaved),
            (carriers, Color.FromArgb(255, 170, 30), CarriersUnsaved),
            (L.F("Arena safe zone {0}", settings.BossArenaSafeZone.ToString("0")), Color.FromArgb(255, 90, 200), ArenaSafeUnsaved)
        };

        float width = 0f;
        float line = 0f;
        using var font = new Font(Font.FontFamily, Math.Max(7.5f, Font.Size - 1f));
        foreach ((string text, _, _) in rows)
        {
            SizeF size = g.MeasureString(text, font);
            width = Math.Max(width, size.Width);
            line = Math.Max(line, size.Height);
        }
        float rowH = line + 1f;
        float boxW = width + 28f;
        float boxH = rows.Length * rowH + 8f;
        float left = 8f;
        float top = Math.Max(8f, Height - boxH - 8f);
        var box = new RectangleF(left, top, boxW, boxH);
        using (var back = new SolidBrush(Color.FromArgb(210, palette.Back))) g.FillRectangle(back, box);
        using (var border = new Pen(palette.Border)) g.DrawRectangle(border, box.X, box.Y, box.Width, box.Height);
        float y = top + 4f;
        foreach ((string text, Color? swatch, bool unsaved) in rows)
        {
            if (swatch.HasValue)
            {
                using var chip = new SolidBrush(swatch.Value);
                g.FillRectangle(chip, left + 6f, y + (rowH - 8f) / 2f, 8f, 8f);
            }
            using var ink = new SolidBrush(unsaved ? palette.AccentText : (swatch.HasValue ? palette.Text : palette.Muted));
            g.DrawString(text, font, ink, left + 20f, y);
            y += rowH;
        }
    }

    private void DrawPreviewBadge(Graphics g, Theme.Palette palette)
    {
        if (!ShowPreview) return;
        string text = L.T("Preview");
        SizeF size = g.MeasureString(text, Font);
        var box = new RectangleF(Width - size.Width - 22f, 8f, size.Width + 12f, size.Height + 4f);
        using var back = new SolidBrush(palette.Accent);
        using var ink = new SolidBrush(palette.AccentInk);
        g.FillRectangle(back, box);
        g.DrawString(text, Font, ink, box.X + 6f, box.Y + 2f);
    }

    // ------------------------------------------------------------------ the settings drawn on the map

    // Radius in units to pixels of the picture.
    private float Pixels(float units, RectangleF rect) => units / (2f * (map?.Radius ?? 650f)) * rect.Width;

    private void Circle(Graphics g, RectangleF rect, float x, float y, float radius, Brush? fill, Pen? pen)
    {
        if (radius <= 0f) return;
        PointF c = ToScreen(x, y, rect);
        float r = Pixels(radius, rect);
        if (fill != null) g.FillEllipse(fill, c.X - r, c.Y - r, 2f * r, 2f * r);
        if (pen != null) g.DrawEllipse(pen, c.X - r, c.Y - r, 2f * r, 2f * r);
    }

    private bool MouseInWorld(RectangleF rect, out PointF world)
    {
        world = PointF.Empty;
        if (mouse.X < 0 || map == null) return false;
        world = ToWorld(mouse, rect);
        return world.X * world.X + world.Y * world.Y <= map.Radius * map.Radius;
    }

    // The ordinary spawn sites (not a boss arena) within a distance of a point.
    private int SitesWithin(PointF center, float radius)
    {
        if (map?.Sites == null) return 0;
        int count = 0;
        foreach (int[] site in map.Sites)
        {
            if (site.Length < 4 || site[3] != 0) continue;
            float dx = site[0] - center.X, dy = site[1] - center.Y;
            if (dx * dx + dy * dy <= radius * radius) count++;
        }
        return count;
    }

    private void DrawOverlays(Graphics g, RectangleF rect)
    {
        if (map == null || Overlays == WorldMapOverlays.None) return;
        WorldOverlaySettings settings = Settings;
        // Everything stays inside the round world.
        using var clip = new GraphicsPath();
        clip.AddEllipse(rect);
        g.SetClip(clip);
        try
        {
            if (Overlays.HasFlag(WorldMapOverlays.Carriers) && settings.CarriersEnabled && !settings.CarriersFromKillsOnly)
            {
                // A carrier is placed at a distance from the spawn between the two rings (never closer than 60 units to the border).
                float outer = Math.Min(settings.CarrierMaxDistance, map.Radius - 60f);
                using var ring = new GraphicsPath(FillMode.Alternate);
                PointF spawnAt = ToScreen(map.Spawn.X, map.Spawn.Y, rect);
                float rOuter = Pixels(outer, rect), rInner = Pixels(settings.CarrierMinDistance, rect);
                ring.AddEllipse(spawnAt.X - rOuter, spawnAt.Y - rOuter, 2f * rOuter, 2f * rOuter);
                ring.AddEllipse(spawnAt.X - rInner, spawnAt.Y - rInner, 2f * rInner, 2f * rInner);
                using var amber = new SolidBrush(Color.FromArgb(46, 255, 170, 30));
                using var amberPen = new Pen(Color.FromArgb(210, 255, 170, 30), 1.5f) { DashStyle = DashStyle.Dash };
                g.FillPath(amber, ring);
                Circle(g, rect, map.Spawn.X, map.Spawn.Y, outer, null, amberPen);
                Circle(g, rect, map.Spawn.X, map.Spawn.Y, settings.CarrierMinDistance, null, amberPen);
            }

            if (Overlays.HasFlag(WorldMapOverlays.Edge))
            {
                if (settings.EdgeMode == "wall")
                {
                    using var wall = new Pen(Color.FromArgb(235, 255, 120, 40), 2f) { DashStyle = DashStyle.Dash };
                    Circle(g, rect, 0f, 0f, map.Radius - settings.EdgeMargin, null, wall);
                }
                else if (settings.EdgeMode == "nexus")
                {
                    using var edge = new Pen(Color.FromArgb(235, 255, 80, 60), 3f);
                    Circle(g, rect, 0f, 0f, map.Radius - 1.5f, null, edge);
                }
            }

            if (Overlays.HasFlag(WorldMapOverlays.SafeZone) && settings.SafeZoneRadius > 0f)
            {
                using var fill = new SolidBrush(Color.FromArgb(78, 230, 50, 50));
                using var pen = new Pen(Color.FromArgb(240, 255, 90, 90), 2f) { DashStyle = DashStyle.Dash };
                Circle(g, rect, settings.SpawnX, settings.SpawnY, settings.SafeZoneRadius, fill, pen);
            }

            if (Overlays.HasFlag(WorldMapOverlays.ArenaSafe) && settings.BossArenaSafeZone > 0f)
            {
                using var fill = new SolidBrush(Color.FromArgb(52, 255, 70, 190));
                using var pen = new Pen(Color.FromArgb(235, 255, 90, 200), 2f) { DashStyle = DashStyle.Dash };
                foreach (WorldMapData.ArenaEntry arena in map.Arenas)
                {
                    PointF[] zone = ArenaSafeZoneCorners(arena, settings.BossArenaSafeZone, rect);
                    g.FillPolygon(fill, zone);
                    g.DrawPolygon(pen, zone);
                }
            }

            PointF reachAt = ReachAnchor(rect);
            if (Overlays.HasFlag(WorldMapOverlays.Sites) && map.Sites != null)
            {
                bool reach = Overlays.HasFlag(WorldMapOverlays.Reach);
                PointF hover = reach ? reachAt : PointF.Empty;
                float reachSquared = settings.SpawnRadius * settings.SpawnRadius;
                using var normal = new SolidBrush(Color.FromArgb(235, 255, 255, 255));
                using var near = new SolidBrush(SiteInReach);
                using var outline = new Pen(Color.FromArgb(200, 0, 0, 0), 1f);
                foreach (int[] site in map.Sites)
                {
                    if (site.Length < 4 || site[3] != 0) continue;
                    PointF at = ToScreen(site[0], site[1], rect);
                    float dx = site[0] - hover.X, dy = site[1] - hover.Y;
                    bool inReach = reach && dx * dx + dy * dy <= reachSquared;
                    float r = inReach ? 4.2f : 3f;
                    g.FillEllipse(inReach ? near : normal, at.X - r, at.Y - r, 2f * r, 2f * r);
                    g.DrawEllipse(outline, at.X - r, at.Y - r, 2f * r, 2f * r);
                }
            }

            if (Overlays.HasFlag(WorldMapOverlays.Reach))
            {
                PointF where = reachAt;
                using var spawnFill = new SolidBrush(SpawnReachFill);
                using var spawnPen = ReachPen(SpawnReachLine, 2f, DashStyle.Solid);
                using var wakePen = ReachPen(WakeReachLine, 2f, DashStyle.Dash);
                using var viewPen = ReachPen(ViewReachLine, 1.5f, DashStyle.Dot);
                using var despawnPen = ReachPen(DespawnReachLine, 1.5f, DashStyle.Dot);
                using var freezePen = ReachPen(FreezeReachLine, 1.5f, DashStyle.DashDot);
                using var minSpawnPen = ReachPen(MinSpawnReachLine, 1.5f, DashStyle.Dash);
                using var questPen = ReachPen(QuestMinReachLine, 1.5f, DashStyle.Dash);
                Circle(g, rect, where.X, where.Y, settings.DespawnRadius, null, despawnPen);
                Circle(g, rect, where.X, where.Y, settings.SpawnRadius, spawnFill, spawnPen);
                Circle(g, rect, where.X, where.Y, settings.WakeRadius, null, wakePen);
                Circle(g, rect, where.X, where.Y, settings.ViewRadius, null, viewPen);
                // The small ones last, so they stay on top of the big ones.
                Circle(g, rect, where.X, where.Y, EffectiveSpawnGap(settings.MinSpawnDistance), null, minSpawnPen);
                Circle(g, rect, where.X, where.Y, EffectiveSpawnGap(settings.QuestSpawnMinDistance), null, questPen);
                Circle(g, rect, where.X, where.Y, settings.FreezeDistance, null, freezePen);
            }
        }
        finally
        {
            g.ResetClip();
        }
    }

    // The circles of "Reach at the mouse": the map draws them and the tooltip's legend repeats them, so the colors live here once.
    private static readonly Color SpawnReachFill = Color.FromArgb(34, 70, 150, 255);
    private static readonly Color SpawnReachLine = Color.FromArgb(235, 90, 170, 255);
    private static readonly Color WakeReachLine = Color.FromArgb(235, 255, 150, 40);
    private static readonly Color ViewReachLine = Color.FromArgb(235, 70, 220, 120);
    private static readonly Color DespawnReachLine = Color.FromArgb(200, 210, 210, 210);
    private static readonly Color FreezeReachLine = Color.FromArgb(235, 120, 225, 235);
    private static readonly Color MinSpawnReachLine = Color.FromArgb(235, 190, 140, 255);
    private static readonly Color QuestMinReachLine = Color.FromArgb(235, 255, 120, 150);
    private static readonly Color SiteInReach = Color.FromArgb(255, 255, 214, 40);

    private static Pen ReachPen(Color color, float width, DashStyle dash) => new Pen(color, width) { DashStyle = dash };

    // The server never keeps a distance past 80% of the spawn distance (WorldSpawnRules.Effective), so the circle shows what it really keeps.
    private float EffectiveSpawnGap(float distance) => distance <= 0f ? 0f : SteambirdsShared.WorldSpawnRules.Effective(distance, Settings.SpawnRadius);

    // One row of the legend in the tooltip: a sample of the circle (or of a site dot) and what it means.
    private sealed record ReachLegendRow(string Text, Color Line, float Width, DashStyle Dash, bool Filled, bool Dot);

    // What each circle around the mouse means, in the same order as the checkbox's tip. The view circle is left out when
    // viewRadius is 0 (the game shows every enemy, so there is no circle).
    private List<ReachLegendRow> ReachLegend()
    {
        WorldOverlaySettings settings = Settings;
        var rows = new List<ReachLegendRow>
        {
            new ReachLegendRow(L.F("Spawn ({0}): the spawn sites inside it create their enemies", settings.SpawnRadius.ToString("0")),
                SpawnReachLine, 2f, DashStyle.Solid, true, false),
            new ReachLegendRow(L.F("Wake ({0}): a sleeping enemy attacks a plane inside it", settings.WakeRadius.ToString("0")),
                WakeReachLine, 2f, DashStyle.Dash, false, false)
        };
        if (settings.ViewRadius > 0f)
            rows.Add(new ReachLegendRow(L.F("View ({0}): the game shows the enemies inside it", settings.ViewRadius.ToString("0")),
                ViewReachLine, 1.5f, DashStyle.Dot, false, false));
        rows.Add(new ReachLegendRow(L.F("Despawn ({0}): enemies are removed when every plane is farther", settings.DespawnRadius.ToString("0")),
            DespawnReachLine, 1.5f, DashStyle.Dot, false, false));
        if (settings.FreezeDistance > 0f)
            rows.Add(new ReachLegendRow(L.F("Freeze ({0}): an enemy with no plane this close to its group stands still", settings.FreezeDistance.ToString("0")),
                FreezeReachLine, 1.5f, DashStyle.DashDot, false, false));
        if (settings.MinSpawnDistance > 0f)
            rows.Add(new ReachLegendRow(L.F("No new group ({0}): a spawn site waits while a plane is closer", EffectiveSpawnGap(settings.MinSpawnDistance).ToString("0")),
                MinSpawnReachLine, 1.5f, DashStyle.Dash, false, false));
        if (settings.QuestSpawnMinDistance > 0f)
            rows.Add(new ReachLegendRow(L.F("Boss no closer ({0}): the units a biome keeps appear at least this far", EffectiveSpawnGap(settings.QuestSpawnMinDistance).ToString("0")),
                QuestMinReachLine, 1.5f, DashStyle.Dash, false, false));
        if (Overlays.HasFlag(WorldMapOverlays.Sites) && map?.Sites != null)
            rows.Add(new ReachLegendRow(L.T("Spawn site inside the blue circle"), SiteInReach, 1f, DashStyle.Solid, false, true));
        return rows;
    }

    // The zone around a boss arena where no ordinary spawn site is placed: the arena's square grown by "extra" units on each side
    // (WorldArenas.Contains), so it is the same diamond, bigger, with the same sharp corners.
    private PointF[] ArenaSafeZoneCorners(WorldMapData.ArenaEntry arena, float extra, RectangleF rect)
    {
        float h = (arena.Size + 2f * extra) / MathF.Sqrt(2f);
        return new[]
        {
            ToScreen(arena.X, arena.Y + h, rect), ToScreen(arena.X + h, arena.Y, rect),
            ToScreen(arena.X, arena.Y - h, rect), ToScreen(arena.X - h, arena.Y, rect)
        };
    }

    // A boss arena: its square (the sides run along the floor grid, so it shows as a diamond here) and the boss's unit name.
    private void DrawArena(Graphics g, WorldMapData.ArenaEntry arena, RectangleF rect)
    {
        // Half the diagonal of the square: its corners are straight up, down, left and right of the center.
        float h = arena.Size / MathF.Sqrt(2f);
        PointF[] corners =
        {
            ToScreen(arena.X, arena.Y + h, rect), ToScreen(arena.X + h, arena.Y, rect),
            ToScreen(arena.X, arena.Y - h, rect), ToScreen(arena.X - h, arena.Y, rect)
        };
        PointF s = ToScreen(arena.X, arena.Y, rect);
        using var fill = new SolidBrush(Color.FromArgb(90, 40, 10, 10));
        using var edge = new Pen(Color.FromArgb(230, 120, 20, 20), 2f);
        g.FillPolygon(fill, corners);
        g.DrawPolygon(edge, corners);
        using var smaller = new Font(Font.FontFamily, Font.Size - 1f, FontStyle.Bold);
        using var textBrush = new SolidBrush(Color.White);
        using var shadow = new SolidBrush(Color.FromArgb(200, 0, 0, 0));
        SizeF size = g.MeasureString(arena.Boss, smaller);
        g.DrawString(arena.Boss, smaller, shadow, s.X - size.Width / 2 + 1, s.Y - size.Height / 2 + 1);
        g.DrawString(arena.Boss, smaller, textBrush, s.X - size.Width / 2, s.Y - size.Height / 2);
    }

    private void DrawCarrier(Graphics g, WorldLiveData.CarrierInfo carrier, RectangleF rect)
    {
        PointF s = ToScreen(carrier.X, carrier.Y, rect);
        var diamond = new[] { new PointF(s.X, s.Y - 8), new PointF(s.X + 8, s.Y), new PointF(s.X, s.Y + 8), new PointF(s.X - 8, s.Y) };
        using var fill = new SolidBrush(Color.FromArgb(255, 150, 30));
        using var edge = new Pen(Color.Black, 1.5f);
        g.FillPolygon(fill, diamond);
        g.DrawPolygon(edge, diamond);
    }

    private void DrawPlayer(Graphics g, WorldLiveData.PlayerInfo player, RectangleF rect)
    {
        if (!player.X.HasValue || !player.Y.HasValue) return;
        PointF s = ToScreen(player.X.Value, player.Y.Value, rect);
        Color color = player.Alive ? ColorOfPlayer(player.Name) : Color.Gray;
        bool selected = player.Name == SelectedPlayer;
        if (selected)
        {
            using var ring = new Pen(Color.White, 2f);
            g.DrawEllipse(ring, s.X - 11, s.Y - 11, 22, 22);
        }
        if (player.Rotation.HasValue)
        {
            // 0 = +Y (up on the map), clockwise.
            double r = player.Rotation.Value * Math.PI / 180.0;
            using var heading = new Pen(color, 2.5f);
            g.DrawLine(heading, s.X, s.Y, s.X + (float)Math.Sin(r) * 14f, s.Y - (float)Math.Cos(r) * 14f);
        }
        using var fill = new SolidBrush(color);
        using var edge = new Pen(Color.Black, 1.5f);
        g.FillEllipse(fill, s.X - 6, s.Y - 6, 12, 12);
        g.DrawEllipse(edge, s.X - 6, s.Y - 6, 12, 12);

        using var textBrush = new SolidBrush(Color.White);
        using var shadow = new SolidBrush(Color.FromArgb(200, 0, 0, 0));
        using var smaller = new Font(Font.FontFamily, Font.Size - 0.5f, FontStyle.Bold);
        g.DrawString(player.Name, smaller, shadow, s.X + 9, s.Y - 7);
        g.DrawString(player.Name, smaller, textBrush, s.X + 8, s.Y - 8);
    }

    private void DrawHover(Graphics g, RectangleF rect, Theme.Palette palette)
    {
        var lines = new List<(string Text, bool Bold)>();
        List<ReachLegendRow> legend = new List<ReachLegendRow>();
        WorldLiveData.PlayerInfo? player = live != null && live.Active ? PlayerAt(mouse, rect) : null;
        WorldLiveData.CarrierInfo? carrier = player == null && live != null && live.Active ? CarrierAt(mouse, rect) : null;

        if (player != null)
        {
            lines.Add((player.Name, true));
            string plane = player.PlaneClass.Length > 0
                ? player.PlaneClass + (player.PlaneVariant.Length > 0 && player.PlaneVariant != "default" ? " (" + player.PlaneVariant + ")" : "") +
                  (player.PlaneLevel.HasValue ? "  " + L.F("level {0}", player.PlaneLevel.Value) : "")
                : L.T("no plane yet");
            lines.Add((L.T("Plane: ") + plane, false));
            if (player.PilotRank.HasValue) lines.Add((L.F("Pilot rank: {0}", player.PilotRank.Value), false));
            if (player.Region.Length > 0)
                lines.Add((L.T("Zone: ") + player.Region + (player.Tier.HasValue ? "  " + L.F("(tier {0})", player.Tier.Value) : ""), false));
            if (player.X.HasValue && player.Y.HasValue)
                lines.Add((L.F("Position: {0}, {1}", player.X.Value.ToString("0"), player.Y.Value.ToString("0")), false));
            if (player.Distance.HasValue)
                lines.Add((L.F("From the center: {0} units  (elevation {1})", player.Distance.Value.ToString("0"), (player.Elevation ?? 0f).ToString("0")), false));
            if (player.Health.HasValue) lines.Add((L.F("Health: {0}%", (int)Math.Round(player.Health.Value * 100f)), false));
            lines.Add((player.Alive ? L.T("Flying") : L.T("Plane not flying"), false));
            lines.Add((L.F("Shots {0}  ·  hits {1}", player.Shots, player.Hits), false));
            lines.Add((L.F("In the world for {0}", Duration(player.SecondsInWorld)), false));
        }
        else if (carrier != null)
        {
            lines.Add((L.F("Carrier: {0}", carrier.Label), true));
            lines.Add((L.F("Position: {0}, {1}", carrier.X.ToString("0"), carrier.Y.ToString("0")), false));
            lines.Add((L.F("Leaves in {0}", Duration(carrier.SecondsLeft)), false));
        }
        else
        {
            PointF world = ToWorld(mouse, rect);
            if (world.X * world.X + world.Y * world.Y > map!.Radius * map.Radius) return;
            int code = map.CodeAt(world.X, world.Y);
            string region = code >= 0 && code < map.Legend.Count ? (map.Legend[code].Zone.Length > 0 ? map.Legend[code].Zone : map.Legend[code].Name) : "";
            float distance = MathF.Sqrt(world.X * world.X + world.Y * world.Y);
            lines.Add((L.F("{0}, {1}", world.X.ToString("0"), world.Y.ToString("0")), true));
            if (region.Length > 0) lines.Add((region, false));
            lines.Add((L.F("{0} units from the center", distance.ToString("0")), false));
            AddSettingLines(lines, world);
            if (Overlays.HasFlag(WorldMapOverlays.Reach))
            {
                lines.Add((L.T("Enemy reach around the mouse (units)"), true));
                legend = ReachLegend();
            }
        }

        using var bold = new Font(Font, FontStyle.Bold);
        const float SwatchWidth = 28f, SwatchGap = 6f;
        float width = 0f, height = 0f;
        foreach ((string text, bool isBold) in lines)
        {
            SizeF size = g.MeasureString(text, isBold ? bold : Font);
            width = Math.Max(width, size.Width);
            height += size.Height;
        }
        foreach (ReachLegendRow row in legend)
        {
            SizeF size = g.MeasureString(row.Text, Font);
            width = Math.Max(width, SwatchWidth + SwatchGap + size.Width);
            height += size.Height;
        }
        width += 14f;
        height += 10f;
        float left = mouse.X + 16f, top = mouse.Y + 16f;
        if (left + width > Width - 4) left = mouse.X - 16f - width;
        if (top + height > Height - 4) top = Height - 4 - height;
        left = Math.Max(4f, left);
        top = Math.Max(4f, top);

        var box = new RectangleF(left, top, width, height);
        using (var back = new SolidBrush(Color.FromArgb(235, palette.Back))) g.FillRectangle(back, box);
        using (var border = new Pen(palette.Border)) g.DrawRectangle(border, box.X, box.Y, box.Width, box.Height);
        using var text2 = new SolidBrush(palette.Text);
        float y = top + 5f;
        foreach ((string text, bool isBold) in lines)
        {
            Font font = isBold ? bold : Font;
            g.DrawString(text, font, text2, left + 7f, y);
            y += g.MeasureString(text, font).Height;
        }

        // The legend: each sample sits on a dark chip like the map, so a light line (the gray one) shows in the light theme too.
        var smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var chip = new SolidBrush(Color.FromArgb(70, 76, 90));
        foreach (ReachLegendRow row in legend)
        {
            float rowHeight = g.MeasureString(row.Text, Font).Height;
            float centerY = y + rowHeight / 2f;
            var swatch = new RectangleF(left + 7f, centerY - 8f, SwatchWidth, 16f);
            g.FillRectangle(chip, swatch);
            if (row.Dot)
            {
                using var dotFill = new SolidBrush(row.Line);
                using var dotEdge = new Pen(Color.FromArgb(200, 0, 0, 0), 1f);
                g.FillEllipse(dotFill, swatch.X + SwatchWidth / 2f - 4.2f, centerY - 4.2f, 8.4f, 8.4f);
                g.DrawEllipse(dotEdge, swatch.X + SwatchWidth / 2f - 4.2f, centerY - 4.2f, 8.4f, 8.4f);
            }
            else
            {
                if (row.Filled)
                {
                    using var inside = new SolidBrush(Color.FromArgb(90, SpawnReachFill.R, SpawnReachFill.G, SpawnReachFill.B));
                    g.FillRectangle(inside, swatch.X + 1f, swatch.Y + 1f, swatch.Width - 2f, swatch.Height - 2f);
                }
                using var line = ReachPen(row.Line, row.Width, row.Dash);
                g.DrawLine(line, swatch.X + 3f, centerY, swatch.Right - 3f, centerY);
            }
            g.DrawString(row.Text, Font, text2, left + 7f + SwatchWidth + SwatchGap, y);
            y += rowHeight;
        }
        g.SmoothingMode = smoothing;
    }

    // What the settings do at the point under the mouse (the lines under the coordinates).
    private void AddSettingLines(List<(string Text, bool Bold)> lines, PointF world)
    {
        WorldOverlaySettings settings = Settings;
        float fromSpawn = MathF.Sqrt((world.X - settings.SpawnX) * (world.X - settings.SpawnX) + (world.Y - settings.SpawnY) * (world.Y - settings.SpawnY));
        if (Overlays.HasFlag(WorldMapOverlays.SafeZone) && settings.SafeZoneRadius > 0f)
        {
            lines.Add((fromSpawn <= settings.SafeZoneRadius
                ? L.F("Safe zone: no spawn site here ({0} of {1} units from the spawn)", fromSpawn.ToString("0"), settings.SafeZoneRadius.ToString("0"))
                : L.F("{0} units from the spawn (safe zone {1})", fromSpawn.ToString("0"), settings.SafeZoneRadius.ToString("0")), false));
        }
        if (Overlays.HasFlag(WorldMapOverlays.ArenaSafe) && settings.BossArenaSafeZone > 0f && map != null)
        {
            foreach (WorldMapData.ArenaEntry arena in map.Arenas)
            {
                // The square is along the floor grid (45 degrees on the map): the distance to its sides is measured in that frame.
                float dx = world.X - arena.X, dy = world.Y - arena.Y;
                float along = MathF.Abs(dx + dy) / MathF.Sqrt(2f), across = MathF.Abs(dx - dy) / MathF.Sqrt(2f);
                float half = arena.Size / 2f;
                if (MathF.Max(along, across) > half + settings.BossArenaSafeZone) continue;
                lines.Add((MathF.Max(along, across) <= half
                    ? L.F("In the arena of {0}", arena.Boss)
                    : L.F("Safe zone of the arena of {0}: no spawn site here ({1} units)", arena.Boss, settings.BossArenaSafeZone.ToString("0")), false));
                break;
            }
        }
        if (Overlays.HasFlag(WorldMapOverlays.Reach))
        {
            if (!settings.EnemiesEnabled)
            {
                lines.Add((L.T("Enemies are off in world.json"), false));
            }
            else if (map?.Sites != null)
            {
                lines.Add((L.F("Spawn sites within {0} units of a plane here: {1}", settings.SpawnRadius.ToString("0"), SitesWithin(world, settings.SpawnRadius)), false));
            }
        }
    }

    public static string Duration(int seconds)
    {
        seconds = Math.Max(0, seconds);
        return seconds >= 3600 ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}" : $"{seconds / 60}:{seconds % 60:00}";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) picture?.Dispose();
        base.Dispose(disposing);
    }
}
