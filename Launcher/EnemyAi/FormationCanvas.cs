using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The formation preview: a grid like the AI simulator, the points, and the pieces on the same path the server uses.
internal sealed class FormationCanvas : Control
{
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 40 };
    private readonly List<(float X, float Y)> trail = new List<(float X, float Y)>();
    private readonly Dictionary<string, float> health = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> fired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> suppressed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (float X, float Y, float Rot, float Vel)> body = new Dictionary<string, (float, float, float, float)>(StringComparer.OrdinalIgnoreCase);
    private float time;
    private FormationFile? file;
    private int dragPoint = -1;
    private int motion;
    private float anchorX, anchorY, anchorRot, anchorSpeed;
    private bool anchorReady;
    private float goalX, goalY;
    private readonly Dictionary<string, float> deadFor = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

    // The view: the wheel zooms (1 = the size the canvas starts with), a right or middle drag moves it. Pixels, not world units.
    private const float MinZoom = 0.2f;
    private const float MaxZoom = 10f;
    private const float PanLimit = 20000f;
    private float zoom = 1f;
    private float panX, panY;
    private bool panning;
    private bool rightPending;
    private Point rightDownAt;
    private Point lastMouse;

    public FormationCanvas()
    {
        DoubleBuffered = true;
        timer.Tick += (_, _) =>
        {
            if (Playing && file != null)
            {
                float dt = 0.04f * Math.Clamp(SpeedScale, 0.25f, 4f);
                time += dt;
                StepHealth(dt);
                StepLeader(dt);
                StepBodies(dt);
            }
            Invalidate();
        };
        timer.Start();
        VisibleChanged += (_, _) =>
        {
            if (Visible) timer.Start();
            else timer.Stop();
        };
        MouseDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseUp += OnMouseUp;
    }

    public bool Playing { get; set; } = true;
    public bool EditPoints { get; set; }
    public float SpeedScale { get; set; } = 1f;
    public float ClickDamage { get; set; } = 0.25f;
    public float DrainPerSecond { get; set; }
    public bool AutoRespawn { get; set; } = true;

    // 0 = circle, 1 = stands still, 2 = flies to the last click.
    public int Motion
    {
        get => motion;
        set
        {
            if (motion == value) return;
            if (motion == 0)
            {
                (anchorX, anchorY, anchorRot, _) = CirclePose();
                anchorSpeed = 0;
                anchorReady = true;
            }
            motion = value;
        }
    }

    public event Action? Changed;

    public FormationFile? File
    {
        get => file;
        set
        {
            if (ReferenceEquals(file, value)) return;
            file = value;
            trail.Clear();
            body.Clear();
            health.Clear();
            seen.Clear();
            fired.Clear();
            suppressed.Clear();
            deadFor.Clear();
            time = 0f;
            dragPoint = -1;
            anchorReady = false;
        }
    }

    public void ResetView()
    {
        trail.Clear();
        body.Clear();
        health.Clear();
        seen.Clear();
        fired.Clear();
        suppressed.Clear();
        deadFor.Clear();
        time = 0f;
        anchorReady = false;
        Invalidate();
    }

    // Puts every piece back to full health and lets the links run again.
    public void Heal()
    {
        foreach (string key in health.Keys.ToList()) health[key] = 1f;
        suppressed.Clear();
        fired.Clear();
        seen.Clear();
        deadFor.Clear();
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }

    // Back to the first view: the origin in the middle, the starting zoom.
    public void ResetCamera()
    {
        zoom = 1f;
        panX = 0f;
        panY = 0f;
        Invalidate();
    }

    public bool CameraMoved => zoom != 1f || panX != 0f || panY != 0f;

    private float PixelsPerUnit => Math.Max(8f, Math.Min(Width, Height) / 48f) * zoom;

    private Point ToScreen(float x, float y) =>
        new Point((int)(Width / 2f + panX + x * PixelsPerUnit), (int)(Height / 2f + panY - y * PixelsPerUnit));

    private void ToWorld(int sx, int sy, out float x, out float y)
    {
        x = (sx - Width / 2f - panX) / PixelsPerUnit;
        y = (Height / 2f + panY - sy) / PixelsPerUnit;
    }

    // The wheel zooms around the cursor: the point under it stays under it.
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        float before = zoom;
        zoom = Math.Clamp(zoom * MathF.Pow(1.15f, e.Delta / 120f), MinZoom, MaxZoom);
        float k = zoom / before;
        panX = Math.Clamp((e.X - Width / 2f) - (e.X - Width / 2f - panX) * k, -PanLimit, PanLimit);
        panY = Math.Clamp((e.Y - Height / 2f) - (e.Y - Height / 2f - panY) * k, -PanLimit, PanLimit);
        Invalidate();
        base.OnMouseWheel(e);
    }

    private void OnMouseUp(object? sender, MouseEventArgs e)
    {
        dragPoint = -1;
        // A right click that hardly moved is the old right click (remove a point, hit a piece); a drag was the view moving.
        if (e.Button == MouseButtons.Right && rightPending && !panning) RightClick(e.X, e.Y);
        if (e.Button == MouseButtons.Left) return;
        rightPending = false;
        panning = false;
    }

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        Focus(); // a click takes the focus, like the Enemy AI simulator canvas
        lastMouse = e.Location;
        if (e.Button == MouseButtons.Middle)
        {
            panning = true;
            return;
        }
        if (e.Button == MouseButtons.Right)
        {
            // Not known yet whether this is a click or the start of a drag that moves the view.
            rightPending = true;
            panning = false;
            rightDownAt = e.Location;
            return;
        }
        if (file == null || e.Button != MouseButtons.Left) return;
        (float lx, float ly, float rot, _) = Leader();
        if (!EditPoints && Motion == 2)
        {
            ToWorld(e.X, e.Y, out goalX, out goalY);
            return;
        }
        if (!EditPoints) return;
        int hit = HitPoint(e.X, e.Y, lx, ly, rot);
        if (hit >= 0) { dragPoint = hit; return; }
        ToWorld(e.X, e.Y, out float wx, out float wy);
        FormationMotion.ToLocal(lx, ly, rot, wx, wy, out float localX, out float localY);
        file.Points.Add(new FormationPoint
        {
            Id = "p" + (file.Points.Count + 1),
            X = MathF.Round(localX, 2),
            Y = MathF.Round(localY, 2)
        });
        Changed?.Invoke();
    }

    // A right click that did not move: with Edit points on it removes the point under the mouse, otherwise (or on empty ground) it hits the piece.
    private void RightClick(int x, int y)
    {
        if (file == null) return;
        (float lx, float ly, float rot, float speed) = Leader();
        if (EditPoints)
        {
            int hit = HitPoint(x, y, lx, ly, rot);
            if (hit >= 0)
            {
                file.Points.RemoveAt(hit);
                Changed?.Invoke();
                return;
            }
        }
        string? piece = HitPiece(x, y, lx, ly, rot, speed);
        if (piece == null) return;
        if (!health.ContainsKey(piece)) health[piece] = 1f;
        float damage = Math.Clamp(ClickDamage, 0.01f, 1f);
        health[piece] = Math.Max(0f, health[piece] - damage);
    }

    private void StepHealth(float dt)
    {
        if (DrainPerSecond <= 0f && !AutoRespawn) return;
        foreach (string id in health.Keys.ToList())
        {
            if (DrainPerSecond > 0f && health[id] > 0f)
                health[id] = Math.Max(0f, health[id] - DrainPerSecond * dt);
            if (health[id] > 0f)
            {
                deadFor.Remove(id);
                continue;
            }
            deadFor[id] = deadFor.TryGetValue(id, out float waited) ? waited + dt : dt;
            if (!AutoRespawn || deadFor[id] < 1.5f) continue;
            health[id] = 1f;
            deadFor.Remove(id);
            suppressed.Remove(id);
            fired.Clear();
            seen.Clear();
        }
    }

    private void StepLeader(float dt)
    {
        if (Motion != 2) return;
        if (!anchorReady)
        {
            anchorX = 0;
            anchorY = 0;
            anchorRot = 0;
            anchorReady = true;
        }
        float dx = goalX - anchorX;
        float dy = goalY - anchorY;
        float dist = MathF.Sqrt(dx * dx + dy * dy);
        float pace = 6f * Math.Clamp(SpeedScale, 0.25f, 4f);
        if (dist < 0.2f)
        {
            anchorSpeed = 0;
            return;
        }
        anchorRot = MathF.Atan2(dx, dy) * 180f / MathF.PI;
        float step = Math.Min(dist, pace * dt);
        anchorX += dx / dist * step;
        anchorY += dy / dist * step;
        anchorSpeed = pace;
    }

    private (float X, float Y, float Rot, float Speed) CirclePose()
    {
        float angle = time * 28f;
        float speed = 4f * Math.Clamp(SpeedScale, 0.25f, 4f);
        return (MathF.Sin(angle * AiMath.Rad) * 10f, MathF.Cos(angle * AiMath.Rad) * 7f, angle + 90f, speed);
    }

    private void OnMouseMove(object? sender, MouseEventArgs e)
    {
        if (rightPending && !panning && Math.Abs(e.X - rightDownAt.X) + Math.Abs(e.Y - rightDownAt.Y) > 4) panning = true;
        if (panning)
        {
            panX = Math.Clamp(panX + e.X - lastMouse.X, -PanLimit, PanLimit);
            panY = Math.Clamp(panY + e.Y - lastMouse.Y, -PanLimit, PanLimit);
            lastMouse = e.Location;
            Invalidate();
            return;
        }
        lastMouse = e.Location;
        if (dragPoint < 0 || file == null || dragPoint >= file.Points.Count) return;
        (float lx, float ly, float rot, _) = Leader();
        ToWorld(e.X, e.Y, out float wx, out float wy);
        FormationMotion.ToLocal(lx, ly, rot, wx, wy, out float localX, out float localY);
        file.Points[dragPoint].X = MathF.Round(localX, 2);
        file.Points[dragPoint].Y = MathF.Round(localY, 2);
        Changed?.Invoke();
    }

    // Keep enough of the path for the last chain piece. A fixed cap of samples cuts a long snake off the curve.
    private void KeepTrail(float lx, float ly)
    {
        float needed = 12f;
        if (file != null)
        {
            List<FormationSlot> slots = file.Expand();
            needed = FormationMotion.TrailNeeded(slots, file.Spacing, slots.Count);
        }
        FormationMotion.TrimTrail(trail, lx, ly, needed);
    }

    private void StepBodies(float dt)
    {
        if (file == null) return;
        (float lx, float ly, float rot, float speed) = Leader();
        if (trail.Count == 0 || AiMath.Distance(trail[^1].X, trail[^1].Y, lx, ly) >= 0.5f) trail.Add((lx, ly));
        KeepTrail(lx, ly);
        foreach (FormationSlot slot in file.Expand())
        {
            FormationMotion.Pose target = FormationMotion.Place(slot, lx, ly, rot, speed, file.Spacing, trail, file.Points, time);
            if (!body.TryGetValue(slot.Id, out (float X, float Y, float Rot, float Vel) at))
            {
                body[slot.Id] = (target.X, target.Y, target.Rot, target.Speed);
                continue;
            }
            // The same rule as the server: a slot, a chain and a ring are placed exactly on the spot (a fast ring does not lag behind).
            if (slot.Rigid)
            {
                body[slot.Id] = (target.X, target.Y, target.Rot, target.Speed);
                continue;
            }
            float x = at.X, y = at.Y, facing = at.Rot, vel = at.Vel;
            if (slot.Kind == "follow")
            {
                float own = 8f;
                float turn = 180f;
                if (EditorAssets.Current.Units.TryGetValue(slot.Unit, out GameUnit? unit))
                {
                    if (unit.VelMax > 1) own = (float)unit.VelMax;
                    if (unit.Turn > 1) turn = (float)unit.Turn;
                }
                float top = Math.Max(own, speed);
                FormationMotion.Follow(ref x, ref y, ref facing, ref vel, target, speed, 0f, top, turn, dt);
            }
            else
            {
                float pace = slot.TravelSpeed > 0.05f ? slot.TravelSpeed : 4f;
                FormationMotion.StepToward(ref x, ref y, ref facing, ref vel, target, pace, dt);
            }
            body[slot.Id] = (x, y, facing, vel);
        }
    }

    private (float X, float Y, float Rot, float Speed) Leader()
    {
        if (Motion == 0) return CirclePose();
        if (!anchorReady)
        {
            anchorX = 0;
            anchorY = 0;
            anchorRot = 0;
            anchorSpeed = 0;
            anchorReady = true;
        }
        return (anchorX, anchorY, anchorRot, anchorSpeed);
    }

    private int HitPoint(int mx, int my, float lx, float ly, float rot)
    {
        if (file == null) return -1;
        int best = -1;
        float bestD = 12f;
        for (int i = 0; i < file.Points.Count; i++)
        {
            FormationMotion.Pose at = FormationMotion.Slot(lx, ly, 0f, 0f, file.Points[i].X, file.Points[i].Y);
            Point p = ToScreen(at.X, at.Y);
            float d = MathF.Sqrt((p.X - mx) * (p.X - mx) + (p.Y - my) * (p.Y - my));
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    private string? HitPiece(int mx, int my, float lx, float ly, float rot, float speed)
    {
        string? best = null;
        float bestD = 14f;
        void Consider(string id, float wx, float wy)
        {
            Point p = ToScreen(wx, wy);
            float d = MathF.Sqrt((p.X - mx) * (p.X - mx) + (p.Y - my) * (p.Y - my));
            if (d < bestD) { bestD = d; best = id; }
        }
        Consider("leader", lx, ly);
        if (file == null) return best;
        foreach (FormationSlot slot in file.Expand())
        {
            if (body.TryGetValue(slot.Id, out (float X, float Y, float Rot, float Vel) at)) Consider(slot.Id, at.X, at.Y);
            else
            {
                FormationMotion.Pose pose = FormationMotion.Place(slot, lx, ly, rot, speed, file.Spacing, trail, file.Points, time);
                Consider(slot.Id, pose.X, pose.Y);
            }
        }
        return best;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        PaintScene(e.Graphics);
        DrawCameraNote(e.Graphics, Theme.P);
    }

    // The zoom and a reminder of how to get back, while the view is not the first one.
    private void DrawCameraNote(Graphics g, Theme.Palette palette)
    {
        if (!CameraMoved) return;
        string text = L.F("Zoom {0}%  (Reset view puts it back)", ((int)MathF.Round(zoom * 100f)).ToString());
        Size size = TextRenderer.MeasureText(text, Font);
        TextRenderer.DrawText(g, text, Font, new Point(Math.Max(4, Width - size.Width - 8), Math.Max(4, Height - size.Height - 6)), palette.Muted);
    }

    private void PaintScene(Graphics g)
    {
        Theme.Palette palette = Theme.P;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(palette.Input);
        DrawGrid(g, palette);
        if (file == null)
        {
            TextRenderer.DrawText(g, L.T("Pick a formation."), Font, ClientRectangle, palette.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        (float lx, float ly, float rot, float speed) = Leader();
        if (trail.Count == 0 || AiMath.Distance(trail[^1].X, trail[^1].Y, lx, ly) >= 0.5f) trail.Add((lx, ly));
        KeepTrail(lx, ly);

        if (file.Points.Count >= 2)
        {
            Point[] poly = file.Points.Select(p =>
            {
                FormationMotion.Pose at = FormationMotion.Slot(lx, ly, 0f, 0f, p.X, p.Y);
                return ToScreen(at.X, at.Y);
            }).ToArray();
            using var pen = new Pen(Color.FromArgb(140, palette.Accent), 1.5f) { DashStyle = DashStyle.Dash };
            g.DrawPolygon(pen, poly);
        }
        for (int i = 0; i < file.Points.Count; i++)
        {
            FormationMotion.Pose at = FormationMotion.Slot(lx, ly, 0f, 0f, file.Points[i].X, file.Points[i].Y);
            Point p = ToScreen(at.X, at.Y);
            using var brush = new SolidBrush(palette.Accent);
            g.FillRectangle(brush, p.X - 4, p.Y - 4, 8, 8);
            TextRenderer.DrawText(g, file.Points[i].Id, Font, new Point(p.X + 6, p.Y - 8), palette.Muted);
        }

        var actors = new List<FormationActor>();
        var poses = new Dictionary<string, (float X, float Y, float Rot)>(StringComparer.OrdinalIgnoreCase);
        void Actor(string id, string role, int order, bool leader, int chain = -1)
        {
            if (!health.ContainsKey(id)) health[id] = 1f;
            actors.Add(new FormationActor
            {
                Id = id, Role = role, RoleOrder = order, IsLeader = leader, Alive = health[id] > 0f,
                HealthFraction = health[id], ShieldSuppressed = suppressed.Contains(id), ChainIndex = chain
            });
        }
        Actor("leader", "", 0, true);
        poses["leader"] = (lx, ly, rot);
        var roleCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (FormationSlot slot in file.Expand())
        {
            roleCount.TryGetValue(slot.Role, out int n);
            roleCount[slot.Role] = n + 1;
            Actor(slot.Id, slot.Role, n, false, slot.ChainIndex);
            if (body.TryGetValue(slot.Id, out (float X, float Y, float Rot, float Vel) at))
                poses[slot.Id] = (at.X, at.Y, at.Rot);
            else
            {
                FormationMotion.Pose pose = FormationMotion.Place(slot, lx, ly, rot, speed, file.Spacing, trail, file.Points, time);
                poses[slot.Id] = (pose.X, pose.Y, pose.Rot);
            }
        }
        var orders = new List<FormationOrder>();
        FormationRules.Evaluate(file, actors, seen, fired, orders);
        var shielded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (FormationOrder order in orders)
        {
            if (order.ClearShield) suppressed.Add(order.ActorId);
            if (order.Shield && !suppressed.Contains(order.ActorId)) shielded[order.ActorId] = order.Effect ?? "";
            if (order.Kill) health[order.ActorId] = 0f;
            if (order.HealFraction > 0f && health.TryGetValue(order.ActorId, out float hp) && hp > 0f)
                health[order.ActorId] = Math.Min(1f, hp + order.HealFraction);
        }

        var units = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["leader"] = file.Leader?.Unit ?? "" };
        foreach (FormationSlot slot in file.Expand()) units[slot.Id] = slot.Unit;
        // The pieces the leader's AI summons later are drawn from the start (so their place and links can be seen), and marked.
        var summonedIds = new HashSet<string>(file.Expand().Where(s => s.Summoned).Select(s => s.Id), StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, (float X, float Y, float Rot)> pair in poses)
        {
            Point p = ToScreen(pair.Value.X, pair.Value.Y);
            bool dead = health.TryGetValue(pair.Key, out float hp) && hp <= 0f;
            DrawShip(g, palette, p, pair.Value.Rot, units.TryGetValue(pair.Key, out string? unit) ? unit : "", dead, pair.Key == "leader");
            if (shielded.TryGetValue(pair.Key, out string? look))
            {
                Color ring = look.Equals("tankShield", StringComparison.OrdinalIgnoreCase) ? Color.Goldenrod : Color.DeepSkyBlue;
                using var pen = new Pen(ring, 2f);
                g.DrawEllipse(pen, p.X - 18, p.Y - 18, 36, 36);
            }
            TextRenderer.DrawText(g, pair.Key + (summonedIds.Contains(pair.Key) ? "  (" + L.T("summoned") + ")" : ""), Font, new Point(p.X + 16, p.Y - 8),
                summonedIds.Contains(pair.Key) ? palette.Muted : palette.Text);
        }
    }

    private void DrawShip(Graphics g, Theme.Palette palette, Point at, float rot, string unit, bool dead, bool leader)
    {
        AssetPicture? picture = unit.Length == 0 ? null : EditorAssets.Current.PictureOfUnit(unit);
        if (picture != null)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(at.X, at.Y);
            g.RotateTransform(rot);
            float half = Math.Max(10f, (float)(picture.Half * PixelsPerUnit));
            if (dead)
            {
                using var attributes = new ImageAttributes();
                attributes.SetColorMatrix(new ColorMatrix { Matrix33 = 0.35f });
                g.DrawImage(picture.Image, new[] { new PointF(-half, -half), new PointF(half, -half), new PointF(-half, half) },
                    new RectangleF(0, 0, picture.Image.Width, picture.Image.Height), GraphicsUnit.Pixel, attributes);
            }
            else g.DrawImage(picture.Image, -half, -half, half * 2f, half * 2f);
            g.Restore(state);
            if (!dead) return;
            using var pen = new Pen(Color.FromArgb(210, 230, 90, 40), 2f);
            g.DrawLine(pen, at.X - half, at.Y - half, at.X + half, at.Y + half);
            g.DrawLine(pen, at.X - half, at.Y + half, at.X + half, at.Y - half);
            return;
        }
        Color fill = dead ? palette.Muted : leader ? Color.OrangeRed : Color.SteelBlue;
        using var brush = new SolidBrush(fill);
        g.FillEllipse(brush, at.X - 9, at.Y - 9, 18, 18);
        float face = rot * MathF.PI / 180f;
        g.DrawLine(Pens.White, at.X, at.Y, at.X + MathF.Sin(face) * 12f, at.Y - MathF.Cos(face) * 12f);
    }

    private void DrawGrid(Graphics g, Theme.Palette palette)
    {
        float step = 4f * PixelsPerUnit;
        while (step < 14f) step *= 2f;
        using var pen = new Pen(Color.FromArgb(48, palette.Muted), 1f);
        float ox = Width / 2f + panX;
        float oy = Height / 2f + panY;
        // The first line at or left of / above the edge, then one every step: the grid follows the view wherever the origin is.
        for (float x = ox - MathF.Ceiling(ox / step) * step; x < Width; x += step) g.DrawLine(pen, x, 0, x, Height);
        for (float y = oy - MathF.Ceiling(oy / step) * step; y < Height; y += step) g.DrawLine(pen, 0, y, Width, y);
        using var axis = new Pen(Color.FromArgb(110, palette.Muted), 1f);
        g.DrawLine(axis, ox, 0, ox, Height);
        g.DrawLine(axis, 0, oy, Width, oy);
    }
}
