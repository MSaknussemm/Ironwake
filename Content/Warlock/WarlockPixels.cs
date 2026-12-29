using System;
using Microsoft.Xna.Framework;

namespace Ironwake.Content.Warlock;

// All contours are built from whole two-pixel steps relative to a shared origin.
internal static partial class WarlockFx
{
    internal static readonly Color Copper = new(206, 84, 45);
    internal static readonly Color Hot = new(255, 183, 119);
    internal static readonly Color DeepTeal = new(37, 62, 80);
    internal static readonly Color Teal = new(51, 87, 107);
    internal static readonly Color Foam = new(122, 173, 180);
    private static readonly Color Bronze = new(103, 44, 32);
    private static readonly Color Obsidian = new(13, 7, 23);
    private const float Tau = MathHelper.TwoPi;

    internal static Vector2 Unit(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));
    private static Vector2 Snap(Vector2 p) => new(MathF.Round(p.X), MathF.Round(p.Y));
    private static int Step(float value) => (int)MathF.Round(value * .5f) * 2;

    internal static void Block(Vector2 at, int w, int h, Color color)
    {
        if (color.A == 0) return;
        Box(new Rectangle((int)at.X - w / 2, (int)at.Y - h / 2, w, h), color);
    }

    internal static void Ward(Vector2 center, float t)
    {
        Vector2 at = Snap(center);
        float opacity = Math.Clamp((1 - t) * 3.3f, 0f, 1f);
        Color glint = new(255, 216, 168);
        // Trace only the six edges. Each sloped step is two pixels high or wide.
        for (int side = 0; side < 6; side++) {
            Vector2 a = Unit((side - 1.5f) * Tau / 6) * 32;
            Vector2 b = Unit((side - .5f) * Tau / 6) * 32;
            int n = side % 3 == 1 ? 16 : 14;
            for (int i = 0; i < n; i++) {
                Vector2 edge = Vector2.Lerp(a, b, i / (float)n);
                float pulse = MathF.Max(0, 1 - MathF.Abs(edge.Y + 38 - t * 116) / 11);
                Color metal = Color.Lerp(side is 0 or 5 ? Hot : Copper, glint, pulse);
                var p = at + new Vector2(Step(edge.X), Step(edge.Y));
                Block(p, 2, side % 3 == 1 ? 2 : 4, metal * opacity);
            }
        }
    }

    internal static void Gate(Vector2 center, int tick, bool exit)
    {
        int elapsed = tick - (exit ? WarlockState.ExitOpens : 0);
        int left = (exit ? WarlockState.GateTime : WarlockState.Transfer + 6) - tick;
        if (elapsed < 0 || left <= 0) return;
        Vector2 at = Snap(center);
        float open = Math.Clamp(Math.Min((elapsed + 1) / 7f, left / 8f), 0, 1);
        float spin = (exit ? -1 : 1) * elapsed * .19f;
        // Recessed throat with a taller silhouette than the area-clearing vortex.
        int height = Math.Max(2, Step(30 * open));
        for (int y = -height; y <= height; y += 2) {
            float f = y / (float)height;
            int half = Step(22 * open * MathF.Sqrt(Math.Max(0f, 1 - f * f))) + 2;
            Vector2 p = at + new Vector2(0, y);
            Block(p, half * 2, 2, Obsidian * (.94f * open));
            Block(p, half, 2, new Color(6, 4, 15) * open);
        }
        PortalBlades.Draw(at, spin, elapsed, open, open, exit);
        int throat = Step(5 * open);
        if (throat > 0) {
            Block(at, throat * 2, throat * 2, Obsidian * open);
            Block(at, throat, throat * 3, Obsidian * open);
        }
    }

    internal static void Rift(Vector2 center, int age, int duration, int radius)
    {
        Vector2 at = Snap(center);
        float fade = Math.Clamp((duration - age) / 12f, 0, 1);
        float open = Math.Clamp((age - 5) / 12f, 0, 1);
        float spin = (age / 2) * .17f;
        // Gaps between the little ingoing shards leave the playfield legible.
        for (int i = 0; i < 34; i++) {
            float run = (age + 13 * i) % 38 / 38f;
            Vector2 ray = Unit(i * 2.4f + spin * .33f + run);
            Vector2 p = ray * (radius * (1f - run * run * .74f));
            int side = i % 4 == 0 ? 4 : 2;
            Block(at + new Vector2(Step(p.X), Step(p.Y)), side, side, (i % 3 == 0 ? Hot : Teal) * fade);
        }

        if (open > 0) RiftBlades.Draw(at, spin, age, open, fade, false);

        // A black opening with offset molten lips, initially a diagonal tear.
        int length = Step((22 + Math.Min(age, 5) * 6) * (1f - open * .75f));
        for (int y = -length; y <= length; y += 2) {
            float shape = 1f - Math.Abs(y) / (float)length;
            int shift = Step(-y * .38f + MathF.Sin((y / 6) * 2) * (4 - open * 3));
            int h = 2 + Step((3 + open * 10) * MathF.Sqrt(shape));
            Vector2 p = at + new Vector2(shift, y);
            Block(p, h * 2, 2, Obsidian * fade);
            Block(p - Vector2.UnitX * h, 4, 2, (y < 0 ? Foam : Teal) * fade);
            Block(p + Vector2.UnitX * h, 4, 2, (y < 4 ? Copper : Hot) * fade);
        }
    }

    private static readonly BladeField RiftBlades = new(WarlockState.RiftRadius, 1f, .12f);
    private static readonly BladeField PortalBlades = new(40, .8f, .21f);
}
