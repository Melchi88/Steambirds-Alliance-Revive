using SteambirdsAi;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The markers the simulated AI sets (Shared\EnemyAi\AiWorld.cs) and the home leash of the edited unit, drawn on the arena: a diamond and
// the name of each marker, and a faint circle around home as far as the unit may be pulled (the game's maxHomeDistance of the unit).
internal sealed partial class AiSimView
{
    private sealed partial class SimCanvas
    {
        private void DrawMarkers(Graphics g, Color text, Color accent)
        {
            AiSim sim = view.sim;
            float leash = sim.Unit.MaxHomeDistance * sim.HomeLeash;
            if (leash > 1f)
            {
                PointF home = ToScreen(sim.HomeX, sim.HomeY);
                float r = leash * zoom;
                using var pen = new Pen(Color.FromArgb(70, text), 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                g.DrawEllipse(pen, home.X - r, home.Y - r, r * 2f, r * 2f);
            }
            sim.RefreshMarkerPoints();
            if (sim.MarkerPoints.Count == 0) return;
            using var small = new Font(Font.FontFamily, 7.5f);
            using var fill = new SolidBrush(Color.FromArgb(200, accent));
            using var edge = new Pen(Color.FromArgb(230, text), 1f);
            foreach (AiMarkerPoint marker in sim.MarkerPoints)
            {
                PointF at = ToScreen(marker.X, marker.Y);
                if (at.X < -40 || at.Y < -40 || at.X > Width + 40 || at.Y > Height + 40) continue;
                var diamond = new[] { new PointF(at.X, at.Y - 6), new PointF(at.X + 6, at.Y), new PointF(at.X, at.Y + 6), new PointF(at.X - 6, at.Y) };
                g.FillPolygon(fill, diamond);
                g.DrawPolygon(edge, diamond);
                Size size = TextMeasure.Measure(marker.Name, small);
                TextRenderer.DrawText(g, marker.Name, small, new Point((int)(at.X - size.Width / 2f), (int)(at.Y + 7)), text);
            }
        }
    }
}
