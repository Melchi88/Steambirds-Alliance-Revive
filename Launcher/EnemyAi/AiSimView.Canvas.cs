using System.Diagnostics;
using System.Drawing.Drawing2D;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// Simulator view: the canvas that draws the arena and takes the mouse.
internal sealed partial class AiSimView
{
    // ------------------------------------------------------------------ canvas

    private sealed partial class SimCanvas : Control
    {
        private const float UnitZoom = 7f;
        private readonly AiSimView view;
        private float zoom = UnitZoom;
        private float defaultZoom = UnitZoom;
        private float panX;
        private float panY;
        // The world point in the middle of the view: the origin, or the leader when the view follows it (formation mode).
        private float camX;
        private float camY;

        public float DefaultZoom
        {
            set => zoom = defaultZoom = value;
        }

        public void ResetCamera()
        {
            zoom = defaultZoom;
            panX = 0f;
            panY = 0f;
            Invalidate();
        }
        private bool panning;
        private bool aiming;
        private bool aimingLeader;
        private bool rightMoved;
        private Point rightDown;
        private Point lastMouse;

        public SimCanvas(AiSimView view)
        {
            this.view = view;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            MinimumSize = new Size(120, 120);
        }

        private PointF ToScreen(float x, float y) => new PointF(Width / 2f + panX + (x - camX) * zoom, Height / 2f + panY - (y - camY) * zoom);

        private PointF ToWorld(float px, float py) => new PointF((px - Width / 2f - panX) / zoom + camX, -(py - Height / 2f - panY) / zoom + camY);

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            lastMouse = e.Location;
            // A paused test draws nothing by itself (Tick), so whatever the mouse changes is drawn here and in the handlers below.
            if (view.forFormation && FormationMouseDown(e))
            {
                Invalidate();
                base.OnMouseDown(e);
                return;
            }
            if (e.Button == MouseButtons.Left && (ModifierKeys & Keys.Control) != 0 && view.sim.Leader != null)
            {
                aimingLeader = true;
                SetLeaderGoal(e.Location);
            }
            else if (e.Button == MouseButtons.Left)
            {
                aiming = true;
                SetGoal(e.Location);
            }
            else
            {
                panning = true;
                rightMoved = false;
                rightDown = e.Location;
            }
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (panning)
            {
                // A right click that hardly moves is a hit on the unit under the mouse; a drag moves the view.
                if (Math.Abs(e.X - rightDown.X) + Math.Abs(e.Y - rightDown.Y) > 4) rightMoved = true;
                if (rightMoved)
                {
                    panX += e.X - lastMouse.X;
                    panY += e.Y - lastMouse.Y;
                }
            }
            else if (aimingLeader)
            {
                SetLeaderGoal(e.Location);
            }
            else if (aiming)
            {
                SetGoal(e.Location);
            }
            else if (view.forFormation)
            {
                FormationMouseMove(e);
            }
            lastMouse = e.Location;
            if (e.Button != MouseButtons.None) Invalidate();
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (panning && e.Button == MouseButtons.Right && !rightMoved && !(view.forFormation && RemovePointAt(e.Location))) HitUnitAt(e.Location);
            aiming = false;
            aimingLeader = false;
            panning = false;
            draggedPoint = -1;
            aimingFormationLeader = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            float before = zoom;
            zoom = Math.Clamp(zoom * (e.Delta > 0 ? 1.15f : 1f / 1.15f), 2f, 40f);
            // Keep the point under the cursor in place.
            float k = zoom / before;
            panX = (e.X - Width / 2f) - (e.X - Width / 2f - panX) * k;
            panY = (e.Y - Height / 2f) - (e.Y - Height / 2f - panY) * k;
            Invalidate();
            base.OnMouseWheel(e);
        }

        // The leader flies to the point (the box says so).
        private void SetLeaderGoal(Point at)
        {
            AiSimUnit? leader = view.sim.Leader;
            if (leader == null) return;
            if (view.leaderBox.SelectedIndex != 1) view.leaderBox.SelectedIndex = 1;
            leader = view.sim.Leader;
            if (leader == null) return;
            PointF world = ToWorld(at.X, at.Y);
            leader.GoalX = world.X;
            leader.GoalY = world.Y;
        }

        // Right click on a unit of the arena: it loses the percent of the box (a shield ignores it, like the server's).
        private void HitUnitAt(Point at)
        {
            AiSimUnit? best = UnitAt(at);
            if (best == null) return;
            best.Damage((float)view.clickDamage.Value / 100f);
            Invalidate();
        }

        private void SetGoal(Point at)
        {
            PointF world = ToWorld(at.X, at.Y);
            if (view.sim.PlayerMode != AiPlayerMode.Goal) view.playerBox.SelectedIndex = Array.IndexOf(PlayerModes, AiPlayerMode.Goal);
            view.sim.GoalX = world.X;
            view.sim.GoalY = world.Y;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Palette p = Theme.P;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(p.Input);
            AiSim sim = view.sim;

            if (view.forFormation) FollowLeader();
            DrawGrid(g, p);
            if (view.forFormation && view.brain == null)
            {
                DrawFormationEmpty(g, p);
                return;
            }

            // Where the player circles, and the home of the unit.
            if (sim.PlayerMode == AiPlayerMode.Circle)
            {
                PointF c = ToScreen(sim.CircleX, sim.CircleY);
                float r = sim.CircleRadius * zoom;
                using var pen = new Pen(Color.FromArgb(70, 80, 140, 220), 1f) { DashStyle = DashStyle.Dot };
                g.DrawEllipse(pen, c.X - r, c.Y - r, r * 2, r * 2);
            }
            if (sim.PlayerMode == AiPlayerMode.Goal)
            {
                PointF goal = ToScreen(sim.GoalX, sim.GoalY);
                using var pen = new Pen(Color.FromArgb(160, 80, 140, 220), 1.5f);
                g.DrawEllipse(pen, goal.X - 6, goal.Y - 6, 12, 12);
            }
            PointF home = ToScreen(sim.HomeX, sim.HomeY);
            using (var pen = new Pen(Color.FromArgb(120, p.Muted), 1f))
            {
                g.DrawLine(pen, home.X - 5, home.Y, home.X + 5, home.Y);
                g.DrawLine(pen, home.X, home.Y - 5, home.X, home.Y + 5);
            }

            DrawMarkers(g, p.Muted, p.AccentText);
            if (view.showRanges && view.brain != null) AiSimOverlay.DrawWeapons(g, sim, ToScreen(sim.X, sim.Y), zoom, Font, GunColor, Size);

            DrawTrail(g);
            DrawTarget(g, p);
            if (view.forFormation) DrawPoints(g, p);
            if (view.showArt) view.shots.DrawTrails(g, sim, ToScreen, zoom);
            DrawBullets(g);
            DrawPlayer(g);
            if (view.forFormation) DrawUnbornPieces(g, p);
            view.looks.Advance(sim);
            view.looks.DrawTrails(g, ToScreen, zoom, sim.Time);
            DrawUnits(g, p);
            // Flashes and sparks are light: the game draws them over the planes.
            if (view.showArt) view.shots.DrawFlashes(g, sim, ToScreen, zoom);
            if (view.showExits && view.brain != null)
            {
                float unitRadius = Math.Max(6f, sim.Unit.Radius * zoom);
                AiSimOverlay.DrawConditions(g, sim, ToScreen(sim.X, sim.Y), unitRadius, zoom, Font, p, Size);
            }
            DrawHud(g, p);
            if (view.brain != null)
            {
                int bottom = Height - 6;
                if (view.showExits) AiSimOverlay.DrawLegend(g, sim, Font, p, Size, bottom);
            }
            if (view.forFormation) DrawCameraNote(g, p);
        }

        private void DrawGrid(Graphics g, Theme.Palette p)
        {
            float step = 10f * zoom;
            if (step < 12f) step *= 2f;
            Color line = Color.FromArgb(50, p.Muted);
            using var pen = new Pen(line, 1f);
            PointF origin = ToScreen(0f, 0f);
            float ox = origin.X;
            float oy = origin.Y;
            for (float x = ox - (float)Math.Ceiling(ox / step) * step; x < Width; x += step) g.DrawLine(pen, x, 0, x, Height);
            for (float y = oy - (float)Math.Ceiling(oy / step) * step; y < Height; y += step) g.DrawLine(pen, 0, y, Width, y);
            using var axis = new Pen(Color.FromArgb(110, p.Muted), 1f);
            g.DrawLine(axis, ox, 0, ox, Height);
            g.DrawLine(axis, 0, oy, Width, oy);
        }

        private void DrawTrail(Graphics g)
        {
            if (view.trail.Count < 2) return;
            PointF[] points = view.trail.Select(t => ToScreen(t.X, t.Y)).ToArray();
            using var pen = new Pen(Color.FromArgb(110, 200, 120, 60), 1.5f);
            g.DrawLines(pen, points);
        }

        // The point the AI is flying to.
        private void DrawTarget(Graphics g, Theme.Palette p)
        {
            AiOutput? o = view.sim.Last;
            if (o == null || view.sim.Dead) return;
            PointF from = ToScreen(view.sim.X, view.sim.Y);
            PointF to = ToScreen(o.TargetX, o.TargetY);
            using (var pen = new Pen(Color.FromArgb(90, 220, 170, 40), 1f) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, from, to);
            using (var pen = new Pen(Color.FromArgb(200, 220, 170, 40), 1.5f))
            {
                g.DrawLine(pen, to.X - 4, to.Y - 4, to.X + 4, to.Y + 4);
                g.DrawLine(pen, to.X - 4, to.Y + 4, to.X + 4, to.Y - 4);
            }
        }

        // Each gun of the unit has its own color: the shots and the gun list of the HUD use it (the same one the weapon list shows).
        private static Color GunColor(int gun, int alpha) => SteambirdsLauncher.Editor.GunPalette.Of(gun, alpha);

        private void DrawBullets(Graphics g)
        {
            if (view.showArt) view.shots.DrawExpired(g, view.sim, ToScreen, zoom);
            foreach (AiSimBullet b in view.sim.Bullets)
            {
                PointF at = ToScreen(b.X, b.Y);
                if (view.showArt && view.shots.DrawBullet(g, view.sim, b, at, zoom, GunColor(b.Gun, 200))) continue;
                using var fill = new SolidBrush(GunColor(b.Gun, 235));
                g.FillEllipse(fill, at.X - 3f, at.Y - 3f, 6f, 6f);
            }
        }

        private void DrawPlayer(Graphics g)
        {
            AiSim sim = view.sim;
            PointF at = ToScreen(sim.PlayerX, sim.PlayerY);
            GraphicsState state = g.Save();
            g.TranslateTransform(at.X, at.Y);
            g.RotateTransform(sim.PlayerRot);
            AssetPicture? plane = view.playerPicture;
            if (plane != null)
            {
                // A 2D picture of a plane of the game, nose up like the unit's: the same turn as the arrow.
                float half = Math.Max(10f, 2.4f * zoom);
                using var attributes = new System.Drawing.Imaging.ImageAttributes();
                attributes.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = sim.PlayerVisible ? 1f : 0.35f });
                g.DrawImage(plane.Image, new[] { new PointF(-half, -half), new PointF(half, -half), new PointF(-half, half) },
                    new RectangleF(0, 0, plane.Image.Width, plane.Image.Height), GraphicsUnit.Pixel, attributes);
                g.Restore(state);
                return;
            }
            var arrow = new[] { new PointF(0, -11), new PointF(8, 9), new PointF(0, 4), new PointF(-8, 9) };
            int alpha = sim.PlayerVisible ? 235 : 90;
            using (var fill = new SolidBrush(Color.FromArgb(alpha, 70, 130, 230))) g.FillPolygon(fill, arrow);
            using (var pen = new Pen(Color.FromArgb(alpha, 30, 60, 140), 1.5f)) g.DrawPolygon(pen, arrow);
            g.Restore(state);
        }

        // The picture of a unit: the edited one has its own; the others come from the game's art.
        private AssetPicture? PictureOf(AiSimUnit u)
        {
            if (u.IsMain) return view.picture;
            return u.Unit.Art.Length > 0 && EditorAssets.Current.HasPictures ? EditorAssets.Current.UnitPicture(u.Unit.Art) : null;
        }

        // The leader and the summoned units first, the edited unit on top.
        private void DrawUnits(Graphics g, Theme.Palette p)
        {
            foreach (AiSimUnit u in view.sim.Units.Where(x => !x.IsMain).ToList()) DrawUnit(g, p, u);
            DrawUnit(g, p, view.sim.Main);
            if (view.forFormation) DrawNames(g);
        }

        private void DrawUnit(Graphics g, Theme.Palette p, AiSimUnit u)
        {
            PointF at = ToScreen(u.X, u.Y);
            float r = Math.Max(6f, u.Unit.Radius * zoom);
            if (view.forFormation) DrawSelection(g, p, u, at, r);

            if (u.Dead)
            {
                using var pen = new Pen(Color.FromArgb(200, 230, 90, 40), 2f);
                g.DrawEllipse(pen, at.X - r * 1.6f, at.Y - r * 1.6f, r * 3.2f, r * 3.2f);
                g.DrawLine(pen, at.X - r, at.Y - r, at.X + r, at.Y + r);
                g.DrawLine(pen, at.X - r, at.Y + r, at.X + r, at.Y - r);
                return;
            }

            // The effect sits under the unit, at the size of its picture (half the side, in world units).
            // A shield look replaces the effect while the shield is up; a shield with no look leaves the effect on.
            bool shieldLook = u.Shielded && u.ShieldEffect.Length > 0;
            string look = shieldLook ? u.ShieldEffect : u.VisualEffect;
            bool drewLook = view.looks.DrawEffect(g, look, at, u.Rot, zoom);

            GraphicsState state = g.Save();
            g.TranslateTransform(at.X, at.Y);
            g.RotateTransform(u.Rot);
            AssetPicture? pic = PictureOf(u);
            // The look of the state: size, opacity and tint (AiLookState).
            if (u.Look.Scale != 1f) g.ScaleTransform(u.Look.Scale, u.Look.Scale);
            if (pic != null)
            {
                float half = (float)(pic.Half * zoom);
                AiSimLookDraw.DrawPicture(g, pic.Image, half, u.Look);
            }
            else
            {
                using (var fill = new SolidBrush(AiSimLookDraw.Tinted(Color.FromArgb(210, 200, 90, 60), u.Look))) g.FillEllipse(fill, -r, -r, r * 2, r * 2);
                var nose = new[] { new PointF(0, -r - 5), new PointF(r * 0.55f, -r * 0.2f), new PointF(-r * 0.55f, -r * 0.2f) };
                using (var fill = new SolidBrush(AiSimLookDraw.Tinted(Color.FromArgb(240, 250, 200, 80), u.Look))) g.FillPolygon(fill, nose);
            }
            g.Restore(state);

            // A shield look whose picture is missing still shows that the shield is up. An empty look draws no bubble, as in the game.
            if (u.Shielded && shieldLook && !drewLook)
            {
                Color bubble = u.ShieldEffect.Equals("tankShield", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(232, 180, 50) : Color.FromArgb(90, 200, 255);
                using var ring = new Pen(Color.FromArgb(200, bubble), 2.5f);
                using var glow = new SolidBrush(Color.FromArgb(45, bubble));
                g.FillEllipse(glow, at.X - r * 1.7f, at.Y - r * 1.7f, r * 3.4f, r * 3.4f);
                g.DrawEllipse(ring, at.X - r * 1.7f, at.Y - r * 1.7f, r * 3.4f, r * 3.4f);
            }

            // Health bar. In a formation the pieces show it only once hurt, or many of them would cover each other.
            bool detailed = u.IsMain && view.showExits;
            float width = Math.Max(detailed ? 64f : 26f, r * 2f);
            float fraction = u.MaxHealth > 0f ? Math.Clamp(u.Health / u.MaxHealth, 0f, 1f) : 0f;
            RectangleF bar = new RectangleF(at.X - width / 2f, at.Y - r - 12f, width, 4f);
            if (!view.forFormation || u.Role != AiSimUnit.RolePart || fraction < 1f)
            {
                using (var back = new SolidBrush(Color.FromArgb(160, 20, 20, 20))) g.FillRectangle(back, bar);
                using var fill = new SolidBrush(fraction > 0.5f ? Color.LimeGreen : fraction > 0.25f ? Color.Gold : Color.OrangeRed);
                g.FillRectangle(fill, bar.X, bar.Y, bar.Width * fraction, bar.Height);
            }
            if (detailed && view.brain != null) AiSimOverlay.DrawHealthMarks(g, view.sim, bar, Font);
            AiSimLookDraw.DrawName(g, p, Font, u, at, r * Math.Max(1f, u.Look.Scale));

            // Icon over the head (an AI state's emote) while the game would show it: the game's own picture when the game files were
            // exported with plugin 1.34.0 or later; else the red ! of Enemy_Exclamation with a dark edge, any other icon as its id.
            AssetPicture? icon = u.Emote.Length > 0 && view.sim.Time < u.EmoteUntil ? EditorAssets.Current.EmotePicture(u.Emote) : null;
            if (icon != null)
            {
                int side = Dpi.Px(this, 30);
                float top = bar.Y - side - (detailed ? 16f : u.IsMain ? 2f : 14f);
                g.DrawImage(icon.Thumb(side), (int)(at.X - side / 2f), (int)top, side, side);
            }
            else if (u.Emote.Length > 0 && view.sim.Time < u.EmoteUntil)
            {
                bool exclamation = string.Equals(u.Emote, "Enemy_Exclamation", StringComparison.OrdinalIgnoreCase);
                string mark = exclamation ? "!" : u.Emote;
                using var font = new Font(Font.FontFamily, exclamation ? 16f : 8f, FontStyle.Bold);
                Size size = TextMeasure.Measure(mark, font);
                float top = bar.Y - size.Height - (detailed ? 16f : u.IsMain ? 2f : 14f);
                var spot = new Point((int)(at.X - size.Width / 2f), (int)top);
                TextRenderer.DrawText(g, mark, font, new Point(spot.X + 1, spot.Y + 1), Color.FromArgb(60, 10, 10));
                TextRenderer.DrawText(g, mark, font, spot, exclamation ? Color.FromArgb(235, 40, 40) : p.Warn);
            }

            // The others say who they are: the leader and the summoned units. In formation mode the leader says it too, the names
            // are drawn together at the end, and the signals the links tell each piece show under it.
            if (view.forFormation)
            {
                bool chosen = Chosen(u);
                AddName(u.IsMain ? L.T("leader") : u.Label, new PointF(at.X, bar.Y - 1), chosen || u.IsMain ? p.Text : p.Muted, chosen,
                    chosen ? 0 : u.IsMain ? 1 : 2);
                if (u.Signals.Count > 0)
                    AddName(string.Join(", ", u.Signals), new PointF(at.X, at.Y + r + 16), p.AccentText, true, 1);
                return;
            }
            if (!u.IsMain)
            {
                string name = u.Role == AiSimUnit.RoleLeader ? L.T("leader") + " " + u.Label : u.Label;
                using var small = new Font(Font.FontFamily, 7.5f);
                Size size = TextMeasure.Measure(name, small);
                TextRenderer.DrawText(g, name, small, new Point((int)(at.X - size.Width / 2f), (int)(bar.Y - size.Height - 1)), p.Muted);
            }
        }

        private void DrawHud(Graphics g, Theme.Palette p)
        {
            AiSim sim = view.sim;
            if (view.brain == null)
            {
                TextRenderer.DrawText(g, L.T("This unit has no AI file. Pick one in the AI picker to see it act."), Font, new Point(10, 10), p.Muted);
                return;
            }
            using var big = new Font(Font.FontFamily, 10f, FontStyle.Bold);
            int y = 8;
            TextRenderer.DrawText(g, (view.forFormation ? L.T("Leader state") : L.T("State")) + ": " + sim.StateId + "  (" + sim.StateTime.ToString("0.0") + "s)", big, new Point(10, y), p.Good);
            y += 22;
            if (view.forFormation) y = DrawFormationHud(g, p, big, y);
            if (sim.Last != null && sim.Last.State.BehaviorId.Length > 0)
            {
                TextRenderer.DrawText(g, L.T("behavior") + ": " + sim.Last.State.BehaviorId, Font, new Point(10, y), p.Muted);
                y += 18;
            }
            if (sim.Shielded || sim.TotalSummoned > 0 || sim.VisualEffect.Length > 0 || sim.VisualEffect2.Length > 0 || sim.Homing || sim.Main.Trail.Length > 0)
            {
                string extra = (sim.Shielded ? L.T("shield up") + "   " : "") +
                    (sim.TotalSummoned > 0 ? L.F("summons alive {0}/{1}", sim.MinionsAlive, sim.TotalSummoned) + "   " : "") +
                    (sim.VisualEffect.Length > 0 ? L.T("effect") + ": " + sim.VisualEffect + "   " : "") +
                    (sim.Main.Trail.Length > 0 ? L.F("engine trail {0}", sim.Main.Trail) + "   " : "") +
                    (sim.VisualEffect2.Length > 0 ? L.F("second effect {0}", sim.VisualEffect2) + "   " : "") +
                    (sim.Homing ? L.T("homing bullets") : "");
                TextRenderer.DrawText(g, extra.TrimEnd(), Font, new Point(10, y), p.Warn);
                y += 18;
            }
            string worn = sim.Shielded && sim.Main.ShieldEffect.Length > 0 ? sim.Main.ShieldEffect : sim.VisualEffect;
            if (worn.Length > 0 && EditorAssets.Current.EffectPicture(worn) == null)
            {
                TextRenderer.DrawText(g, L.T("no picture of this effect"), Font, new Point(10, y), p.Muted);
                y += 18;
            }
            AiSimUnit? leader = sim.Leader;
            if (leader != null)
            {
                string how = leader.Control == AiSimControl.Goal ? L.T("goes where you Ctrl+click") : leader.Control == AiSimControl.Still ? L.T("stands still") : L.T("runs its AI");
                TextRenderer.DrawText(g, L.T("Group leader") + ": " + leader.Label + " (" + (leader.Dead ? L.T("destroyed") : leader.StateId + ", " + L.F("health {0:0}%", leader.MaxHealth > 0 ? leader.Health / leader.MaxHealth * 100f : 0f)) + ", " + how + ")",
                    Font, new Point(10, y), p.Muted);
                y += 18;
            }
            // Game files exported before plugin 1.36.0 have the pictures of the units and no bullets.
            if (view.showArt && EditorAssets.Current.HasPictures && !EditorAssets.Current.HasBulletPictures)
            {
                TextRenderer.DrawText(g, L.T("Shots are plain dots: export the game files again (SteambirdsGameFiles.exe) to see the game's bullets."), Font, new Point(10, y), p.Muted);
                y += 18;
            }
            DrawGunList(g, p, y + 2);
        }

        // The guns of the unit: the bullet it shoots (or, as plain dots, its color); dimmed when the state does not let it fire now.
        private void DrawGunList(Graphics g, Theme.Palette p, int y)
        {
            AiOutput? o = view.sim.Last;
            // A gun with no damage only shows while the state fires it (fire.tracerGuns as a line of dots, fire.harmlessGuns as plain shots).
            foreach (AiGunStats gun in view.sim.Unit.Guns.Where(x => x.Damage > 0f || o != null && o.FireEnabled && (o.IsTracer(x.Index) || o.IsHarmless(x.Index))))
            {
                bool allowed = o != null && o.FireEnabled && (o.Guns.Length == 0 || o.IsTracer(gun.Index) || o.IsHarmless(gun.Index) || Array.IndexOf(o.Guns, gun.Index) >= 0);
                using (var dot = new SolidBrush(GunColor(gun.Index, allowed ? 255 : 90))) g.FillEllipse(dot, 12, y + 4, 9, 9);
                // With the game's art the bullet the gun shoots sits next to its color (the color of its range).
                int text = view.showArt && view.shots.DrawIcon(g, gun, new Rectangle(24, y, 16, 16), allowed) ? 43 : 26;
                string name = gun.Name.Length > 0 ? gun.Name : "gun" + gun.Index;
                string reach = allowed && view.showRanges ? "   -   " + AiSimOverlay.GunSummary(view.sim, gun) : "";
                TextRenderer.DrawText(g, "#" + gun.Index + " " + name + reach + (allowed ? "" : "  (" + L.T("off in this state") + ")"), Font, new Point(text, y), allowed ? p.Text : p.Muted);
                y += 16;
            }
        }
    }
}
