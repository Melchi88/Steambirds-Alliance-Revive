using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.UI;

// The picture of a store product in the launcher (the product picker and the Sales tab). The game's own product pictures are prefab icons
// that the plugin does not export yet, so the launcher draws a tile of its own from what the game's data says: a dye is its color, a trail is
// its color or colors, a plane variant is its pattern and the rest are one shape each, in the color of its kind. Nothing of the game's art
// is used or stored: when the plugin exports the icons, StoreProductArt.Picture is the one place that would return them.
internal static class StoreProductArt
{
    internal enum Kind
    {
        Dye,
        Trail,
        Variant,
        Key,
        Emote,
        Consumable,
        Bundle,
        Slot,
        Other
    }

    // The color words of the game's ids (dye_darkblue_body, unlock_trail_galaxy_orangeblue): a compound like "orangeblue" is two words.
    private static readonly (string Word, Color Color)[] Words =
    {
        ("greenyellow", Color.FromArgb(176, 214, 52)), ("yelloworange", Color.FromArgb(246, 176, 34)), ("orangered", Color.FromArgb(232, 92, 38)),
        ("darkgray", Color.FromArgb(96, 100, 108)), ("gray", Color.FromArgb(150, 154, 162)), ("grey", Color.FromArgb(150, 154, 162)),
        ("magenta", Color.FromArgb(206, 62, 172)), ("purple", Color.FromArgb(142, 72, 204)), ("violet", Color.FromArgb(122, 84, 224)),
        ("orange", Color.FromArgb(242, 142, 30)), ("yellow", Color.FromArgb(242, 218, 48)), ("green", Color.FromArgb(58, 172, 72)),
        ("lemon", Color.FromArgb(236, 232, 70)), ("lime", Color.FromArgb(146, 222, 60)), ("white", Color.FromArgb(238, 240, 244)),
        ("black", Color.FromArgb(36, 38, 44)), ("teal", Color.FromArgb(38, 172, 160)), ("blue", Color.FromArgb(48, 108, 224)),
        ("gold", Color.FromArgb(228, 182, 40)), ("silver", Color.FromArgb(192, 198, 208)), ("pink", Color.FromArgb(240, 128, 176)),
        ("red", Color.FromArgb(216, 52, 46)), ("ice", Color.FromArgb(168, 224, 246)), ("brown", Color.FromArgb(138, 88, 52))
    };

    public static Kind KindOf(GameConfig.StoreProduct product)
    {
        string id = product.Id;
        if (product.Tags.Contains("bundle")) return Kind.Bundle;
        if (product.Tags.Any(t => t.EndsWith("_slot", StringComparison.OrdinalIgnoreCase))) return Kind.Slot;
        if (id.StartsWith("dye_", StringComparison.Ordinal)) return Kind.Dye;
        if (id.Contains("_trail_", StringComparison.Ordinal) || id.StartsWith("trail_", StringComparison.Ordinal)) return Kind.Trail;
        if (id.Contains("emote", StringComparison.OrdinalIgnoreCase)) return Kind.Emote;
        if (id.Contains("playerclass", StringComparison.Ordinal) || product.Tags.Any(t => t.StartsWith("item_variant", StringComparison.Ordinal))) return Kind.Variant;
        if (id.Contains("key_", StringComparison.Ordinal) || product.Tags.Contains("item_key")) return Kind.Key;
        if (product.Tags.Contains("item_consumable") || id.Contains("consumable", StringComparison.Ordinal)) return Kind.Consumable;
        return Kind.Other;
    }

    // The color of a kind that has no color of its own in its id.
    private static Color KindColor(Kind kind) => kind switch
    {
        Kind.Key => Color.FromArgb(226, 178, 44),
        Kind.Emote => Color.FromArgb(240, 196, 60),
        Kind.Consumable => Color.FromArgb(70, 176, 120),
        Kind.Bundle => Color.FromArgb(214, 112, 70),
        Kind.Slot => Color.FromArgb(104, 140, 214),
        Kind.Variant => Color.FromArgb(150, 104, 220),
        Kind.Trail => Color.FromArgb(70, 170, 224),
        Kind.Dye => Color.FromArgb(150, 154, 162),
        _ => Color.FromArgb(128, 134, 148)
    };

    // The colors the id names, in order (a dye: one, a trail: one or two), each with the "dark" and "verydark" of the game applied.
    public static List<Color> ColorsOf(GameConfig.StoreProduct product)
    {
        string[] parts = product.Id.Split('_');
        var colors = new List<Color>();
        foreach (string raw in parts)
        {
            string word = raw;
            float shade = 1f;
            if (word.StartsWith("verydark", StringComparison.Ordinal)) { shade = 0.38f; word = word.Substring(8); }
            else if (word.StartsWith("dark", StringComparison.Ordinal)) { shade = 0.62f; word = word.Substring(4); }
            // "orangeblue": the longest color word first, then what is left.
            while (word.Length > 0)
            {
                (string Word, Color Color) hit = Words.FirstOrDefault(w => word.StartsWith(w.Word, StringComparison.Ordinal));
                if (hit.Word == null)
                {
                    // "flamered", "blastviolet": a leading word that is not a color is skipped letter by letter until a color starts.
                    word = word.Substring(1);
                    continue;
                }
                colors.Add(Shade(hit.Color, shade));
                word = word.Substring(hit.Word.Length);
                shade = 1f;
            }
        }
        return colors;
    }

    private static Color Shade(Color color, float factor) =>
        factor >= 1f ? color : Color.FromArgb(color.A, (int)(color.R * factor), (int)(color.G * factor), (int)(color.B * factor));

    // The picture the game itself draws for the product, when the launcher has one (the plugin does not export them yet): null.
    public static Image? Picture(GameConfig.StoreProduct product) => null;

    // Draws the tile of the product in `r`: a rounded square in the color of its kind, with its shape in front.
    public static void Draw(Graphics g, Rectangle r, GameConfig.StoreProduct product, bool dim)
    {
        Kind kind = KindOf(product);
        List<Color> colors = kind == Kind.Dye || kind == Kind.Trail ? ColorsOf(product) : new List<Color>();
        Color main = colors.Count > 0 ? colors[0] : kind == Kind.Variant ? VariantColor(product) : KindColor(kind);
        Color second = colors.Count > 1 ? colors[1] : main;

        SmoothingMode oldSmoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath tile = Dpi.Rounded(r, Math.Max(4, r.Width / 8)))
        {
            Color back = Theme.Blend(Theme.P.SurfaceAlt, main, kind == Kind.Dye ? 0.0f : 0.20f);
            using var fill = new SolidBrush(dim ? Theme.Blend(back, Theme.P.Surface, 0.5f) : back);
            g.FillPath(fill, tile);
        }

        Rectangle inner = Rectangle.Inflate(r, -r.Width / 5, -r.Height / 5);
        Color ink = dim ? Theme.Blend(main, Theme.P.Surface, 0.5f) : main;
        switch (kind)
        {
            case Kind.Dye:
            {
                // A drop of paint: the color itself, with a light edge so the dark ones show on a dark theme.
                using var brush = new SolidBrush(ink);
                using var edge = new Pen(Color.FromArgb(140, 255, 255, 255), Math.Max(1f, r.Width / 28f));
                Rectangle drop = Rectangle.Inflate(r, -r.Width / 7, -r.Height / 7);
                g.FillEllipse(brush, drop);
                g.DrawEllipse(edge, drop);
                break;
            }
            case Kind.Trail:
            {
                // Two engine plumes in the trail's colors (one color: the same twice).
                float w = Math.Max(2f, r.Width / 9f);
                for (int i = 0; i < 2; i++)
                {
                    Color c = dim ? Theme.Blend(i == 0 ? main : second, Theme.P.Surface, 0.5f) : (i == 0 ? main : second);
                    using var pen = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    float x = inner.Left + inner.Width * (i == 0 ? 0.30f : 0.70f);
                    var points = new[]
                    {
                        new PointF(x, inner.Top), new PointF(x + inner.Width * 0.14f, inner.Top + inner.Height * 0.33f),
                        new PointF(x - inner.Width * 0.14f, inner.Top + inner.Height * 0.66f), new PointF(x, inner.Bottom)
                    };
                    g.DrawCurve(pen, points, 0.6f);
                }
                break;
            }
            case Kind.Key:
            {
                using var pen = new Pen(ink, Math.Max(2f, r.Width / 11f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                float ring = inner.Width * 0.42f;
                g.DrawEllipse(pen, inner.Left, inner.Top + (inner.Height - ring) / 2f, ring, ring);
                float y = inner.Top + inner.Height / 2f;
                g.DrawLine(pen, inner.Left + ring, y, inner.Right, y);
                g.DrawLine(pen, inner.Right - inner.Width * 0.14f, y, inner.Right - inner.Width * 0.14f, y + inner.Height * 0.22f);
                g.DrawLine(pen, inner.Right, y, inner.Right, y + inner.Height * 0.18f);
                break;
            }
            case Kind.Emote:
            {
                using var pen = new Pen(ink, Math.Max(2f, r.Width / 12f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawEllipse(pen, inner);
                using var dot = new SolidBrush(ink);
                float d = Math.Max(2f, inner.Width / 9f);
                g.FillEllipse(dot, inner.Left + inner.Width * 0.32f - d / 2, inner.Top + inner.Height * 0.38f - d / 2, d, d);
                g.FillEllipse(dot, inner.Left + inner.Width * 0.68f - d / 2, inner.Top + inner.Height * 0.38f - d / 2, d, d);
                g.DrawArc(pen, inner.Left + inner.Width * 0.24f, inner.Top + inner.Height * 0.30f, inner.Width * 0.52f, inner.Height * 0.48f, 20, 140);
                break;
            }
            case Kind.Consumable:
            {
                using var brush = new SolidBrush(ink);
                float t = inner.Width * 0.30f;
                g.FillRectangle(brush, inner.Left + (inner.Width - t) / 2f, inner.Top, t, inner.Height);
                g.FillRectangle(brush, inner.Left, inner.Top + (inner.Height - t) / 2f, inner.Width, t);
                break;
            }
            case Kind.Bundle:
            {
                using var pen = new Pen(ink, Math.Max(2f, r.Width / 12f)) { LineJoin = LineJoin.Round };
                g.DrawRectangle(pen, inner.Left, inner.Top + inner.Height * 0.22f, inner.Width, inner.Height * 0.78f);
                g.DrawLine(pen, inner.Left + inner.Width / 2f, inner.Top + inner.Height * 0.22f, inner.Left + inner.Width / 2f, inner.Bottom);
                g.DrawLine(pen, inner.Left, inner.Top + inner.Height * 0.5f, inner.Right, inner.Top + inner.Height * 0.5f);
                break;
            }
            case Kind.Slot:
            {
                using var brush = new SolidBrush(ink);
                float cell = inner.Width * 0.42f;
                for (int row = 0; row < 2; row++)
                {
                    for (int col = 0; col < 2; col++)
                        g.FillRectangle(brush, inner.Left + col * (inner.Width - cell), inner.Top + row * (inner.Height - cell), cell, cell);
                }
                break;
            }
            case Kind.Variant:
            {
                // A diamond with the stripe or star of the pattern's color.
                using var brush = new SolidBrush(ink);
                var diamond = new[]
                {
                    new PointF(inner.Left + inner.Width / 2f, inner.Top), new PointF(inner.Right, inner.Top + inner.Height / 2f),
                    new PointF(inner.Left + inner.Width / 2f, inner.Bottom), new PointF(inner.Left, inner.Top + inner.Height / 2f)
                };
                g.FillPolygon(brush, diamond);
                using var line = new Pen(dim ? Theme.P.Surface : Color.FromArgb(200, 255, 255, 255), Math.Max(1.5f, r.Width / 20f));
                g.DrawLine(line, inner.Left + inner.Width * 0.25f, inner.Top + inner.Height * 0.5f, inner.Right - inner.Width * 0.25f, inner.Top + inner.Height * 0.5f);
                break;
            }
            default:
            {
                using var brush = new SolidBrush(ink);
                g.FillEllipse(brush, Rectangle.Inflate(inner, -inner.Width / 6, -inner.Height / 6));
                break;
            }
        }
        g.SmoothingMode = oldSmoothing;
    }

    // The patterns of the plane variants the game sells (store_unlock_playerclass_<class>_<pattern>).
    private static Color VariantColor(GameConfig.StoreProduct product)
    {
        string id = product.Id;
        if (id.EndsWith("_flames", StringComparison.Ordinal)) return Color.FromArgb(240, 108, 40);
        if (id.EndsWith("_spikes", StringComparison.Ordinal)) return Color.FromArgb(138, 150, 164);
        if (id.EndsWith("_stars", StringComparison.Ordinal)) return Color.FromArgb(244, 204, 64);
        if (id.EndsWith("_tiger", StringComparison.Ordinal)) return Color.FromArgb(236, 152, 40);
        return KindColor(Kind.Variant);
    }
}
