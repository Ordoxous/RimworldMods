#:package SixLabors.ImageSharp@3.1.12
#:package SixLabors.ImageSharp.Drawing@2.1.7
// The repo's Directory.Build.props makes every project a mod library; this one is a plain program
#:property IsRimWorldMod=false
// ImageSharp 3.1's advisories are about decoding crafted images. This only draws and encodes its own PNGs, and
// ImageSharp.Drawing 2 needs ImageSharp 3
#:property NoWarn=$(NoWarn);NU1902;NU1903
#:property OutputType=Exe
#:property RootNamespace=CompactMechaWeaponChangerArt

// Draws Tweaks' compact Mecha Weapon Changer textures (south, east, north; the game mirrors east for west) into
// mod/Textures/Things/Building/Misc. Run from the repo root: dotnet run Tweaks/tools/CompactMechaWeaponChangerArt.cs
// An optional argument names another output folder, for previews.

using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

var outDir = args.Length > 0 ? args[0] : System.IO.Path.Combine("Tweaks", "mod", "Textures", "Things", "Building", "Misc");
Directory.CreateDirectory(outDir);
Art.Draw(outDir, "Ordo_CompactMechaWeaponChanger");
Console.WriteLine($"Wrote the compact changer's textures to {System.IO.Path.GetFullPath(outDir)}");

// In the original's style: top-down grey metal, a thick black outline, soft gradients, a bolted disc chamber with a
// glass hub, round tanks bulging out of the front, red lights, a dark display and a hose. Shapes are laid out in a
// local frame in tile units: u across, v toward the front (the interaction cell side), origin at the tile's centre.
// Each rotation maps that frame onto the canvas; the light stays from the top of the screen.
static class Art
{
    const int Size = 512; // canvas pixels; drawn at drawSize (2,2), so a tile is 256 px (the original has 128)
    const float Tile = Size / 2f;

    public static void Draw(string outDir, string name)
    {
        foreach (var (suffix, rot) in new[] { ("south", 0), ("east", 1), ("north", 2) })
        {
            using var img = new Image<Rgba32>(Size, Size);
            img.Mutate(ctx => Building(ctx, rot));
            img.SaveAsPng(System.IO.Path.Combine(outDir, $"{name}_{suffix}.png"));
        }
    }

    // rot 0 south (front down), 1 east (front right), 2 north (front up)
    static PointF Map(int rot, float u, float v)
    {
        var (x, y) = rot switch
        {
            0 => (u, v),
            1 => (v, -u),
            _ => (-u, -v),
        };
        return new PointF(Size / 2f + x * Tile, Size / 2f + y * Tile);
    }

    static IPath Poly(int rot, IEnumerable<(float u, float v)> pts) =>
        new Polygon(new LinearLineSegment(pts.Select(p => Map(rot, p.u, p.v)).ToArray()));

    static IEnumerable<(float, float)> RoundRect(float u0, float v0, float u1, float v1, float r)
    {
        IEnumerable<(float, float)> Arc(float cu, float cv, float a0)
        {
            for (var i = 0; i <= 8; i++)
            {
                var a = (a0 + 90f * i / 8f) * MathF.PI / 180f;
                yield return (cu + r * MathF.Cos(a), cv + r * MathF.Sin(a));
            }
        }

        return Arc(u1 - r, v1 - r, 0).Concat(Arc(u0 + r, v1 - r, 90)).Concat(Arc(u0 + r, v0 + r, 180)).Concat(Arc(u1 - r, v0 + r, 270));
    }

    static IEnumerable<(float, float)> Rect(float u0, float v0, float u1, float v1) =>
        new[] { (u0, v0), (u1, v0), (u1, v1), (u0, v1) };

    static IPath Circle(int rot, float u, float v, float r) => new EllipsePolygon(Map(rot, u, v), r * Tile);

    // A screen-space gradient over the path's bounds, light at the top
    static Brush Shade(IPath path, string top, string bottom)
    {
        var b = path.Bounds;
        return new LinearGradientBrush(new PointF(b.Left, b.Top), new PointF(b.Left + b.Width * 0.25f, b.Bottom), GradientRepetitionMode.None,
            new ColorStop(0, Color.ParseHex(top)), new ColorStop(1, Color.ParseHex(bottom)));
    }

    static void Fill(IImageProcessingContext ctx, IPath path, string top, string bottom) => ctx.Fill(Shade(path, top, bottom), path);

    static void Fill(IImageProcessingContext ctx, IPath path, string color) => ctx.Fill(Color.ParseHex(color), path);

    static void Line(IImageProcessingContext ctx, IPath path, string color, float width) => ctx.Draw(Color.ParseHex(color), width * Tile, path);

    static void Building(IImageProcessingContext ctx, int rot)
    {
        ctx.SetGraphicsOptions(o => o.Antialias = true);
        const float ow = 0.034f; // outline width, the original's ~5 px at 128 px a tile

        var tanks = new[] { (-0.215f, 0.375f), (0.215f, 0.375f) };
        const float tankR = 0.135f;

        // Outlines first, twice the width, so the fills cover their inner half. The tanks' outline then shows only
        // where they bulge past the body, as on the original
        var body = Poly(rot, RoundRect(-0.47f, -0.46f, 0.47f, 0.42f, 0.07f));
        Line(ctx, body, "111111", ow * 2);
        foreach (var (u, v) in tanks)
        {
            Line(ctx, Circle(rot, u, v, tankR), "111111", ow * 2);
        }

        Fill(ctx, body, "88847f", "77736e");
        // Inner bevel: a lighter rim inside the outline
        Line(ctx, Poly(rot, RoundRect(-0.445f, -0.435f, 0.445f, 0.395f, 0.05f)), "96928d", 0.012f);

        // Floor panel seams
        Line(ctx, Poly(rot, new[] { (-0.445f, 0.05f), (-0.33f, 0.05f) }), "5c5956", 0.008f);
        Line(ctx, Poly(rot, new[] { (0.33f, 0.05f), (0.445f, 0.05f) }), "5c5956", 0.008f);

        // Rear bay: recessed, with the control display and a monitor slit
        var rear = Poly(rot, Rect(-0.42f, -0.41f, 0.42f, -0.29f));
        Fill(ctx, rear, "716e6a", "666360");
        Line(ctx, rear, "55524f", 0.008f);
        var display = Poly(rot, Rect(-0.38f, -0.39f, -0.06f, -0.31f));
        Fill(ctx, display, "3e3a3a");
        Line(ctx, display, "2a2828", 0.01f);
        Fill(ctx, Poly(rot, Rect(-0.355f, -0.372f, -0.2f, -0.356f)), "d8343a");
        Fill(ctx, Poly(rot, Rect(-0.355f, -0.344f, -0.25f, -0.33f)), "d8343a");
        Fill(ctx, Poly(rot, Rect(-0.16f, -0.375f, -0.085f, -0.327f)), "e0393f");
        var slit = Poly(rot, Rect(0.02f, -0.385f, 0.38f, -0.315f));
        Fill(ctx, slit, "4a4e4c", "6c706e");
        Line(ctx, slit, "8f938f", 0.008f);

        // Hose from the rear bay into the chamber housing
        var hose = new PathBuilder();
        hose.AddCubicBezier(Map(rot, 0.30f, -0.29f), Map(rot, 0.40f, -0.25f), Map(rot, 0.41f, -0.16f), Map(rot, 0.33f, -0.12f));
        ctx.Draw(Color.ParseHex("2b2a29"), 0.045f * Tile, hose.Build());
        ctx.Draw(Color.ParseHex("454341"), 0.014f * Tile, hose.Build());

        // Chamber housing
        var housing = Poly(rot, RoundRect(-0.32f, -0.27f, 0.32f, 0.27f, 0.03f));
        Fill(ctx, housing, "8f8b87", "7c7975");
        Line(ctx, housing, "56534f", 0.012f);
        foreach (var (cu, cv) in new[] { (-0.27f, -0.22f), (0.27f, -0.22f), (-0.27f, 0.22f), (0.27f, 0.22f) })
        {
            Fill(ctx, Circle(rot, cu, cv, 0.018f), "5a5754");
        }

        // Red indicator lights down one side of the housing
        foreach (var v in new[] { -0.12f, 0f, 0.12f })
        {
            Fill(ctx, Poly(rot, Rect(-0.375f, v - 0.04f, -0.345f, v + 0.04f)), "5e5b58");
            Fill(ctx, Poly(rot, Rect(-0.368f, v - 0.03f, -0.352f, v + 0.03f)), "e0393f");
        }

        // The disc: drop shadow, plate, rim, bolts, glass hub with a glint
        Fill(ctx, Circle(rot, 0.012f, 0.018f, 0.245f), "4f4c49");
        var disc = Circle(rot, 0f, 0f, 0.24f);
        Fill(ctx, disc, "9a9692", "7a7773");
        Line(ctx, disc, "5a5753", 0.012f);
        Line(ctx, Circle(rot, 0f, 0f, 0.205f), "888480", 0.008f);
        for (var i = 0; i < 10; i++)
        {
            var a = i * MathF.PI * 2 / 10;
            Fill(ctx, Circle(rot, 0.185f * MathF.Cos(a), 0.185f * MathF.Sin(a), 0.013f), "4a4744");
        }

        Fill(ctx, Circle(rot, 0f, 0f, 0.098f), "4e4b48");
        var hub = Circle(rot, 0f, 0f, 0.085f);
        Fill(ctx, hub, "c2c2c2", "8a8a8a");
        Line(ctx, hub, "4e4c4a", 0.016f);
        var glint = new PathBuilder();
        glint.AddArc(Map(rot, 0f, 0f), 0.058f * Tile, 0.058f * Tile, 0, 200, 70);
        ctx.Draw(Color.ParseHex("e6e6e6"), 0.012f * Tile, glint.Build());

        // Front tanks: connectors, then domed caps with a soft highlight up and to the left, a red gauge on one
        foreach (var (u, v) in tanks)
        {
            Fill(ctx, Poly(rot, Rect(u - 0.045f, 0.22f, u + 0.045f, 0.29f)), "7a2e30", "5a2224");
        }

        foreach (var (u, v) in tanks)
        {
            Fill(ctx, Circle(rot, u, v, tankR), "aea9a4", "86827d");
            var p = Map(rot, u, v);
            var glowCentre = new PointF(p.X - 0.035f * Tile, p.Y - 0.04f * Tile);
            ctx.Fill(new RadialGradientBrush(glowCentre, 0.07f * Tile, GradientRepetitionMode.None,
                new ColorStop(0, Color.ParseHex("b4afaaa0")), new ColorStop(1, Color.ParseHex("a39e9900"))), new EllipsePolygon(glowCentre, 0.07f * Tile));
        }

        Fill(ctx, Poly(rot, Rect(0.205f, 0.27f, 0.225f, 0.33f)), "e0393f");
    }
}
