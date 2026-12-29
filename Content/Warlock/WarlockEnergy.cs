using System;
using Microsoft.Xna.Framework;

namespace Ironwake.Content.Warlock;

internal static partial class WarlockFx
{
    internal static readonly Color EmberCore = new(255, 226, 166);


    internal static float EchoOpacity(int age, bool fast, float distance)
    {
        float life = 1f - age / (fast ? 11f : 8f);
        return Math.Max(0, life) * (fast ? .96f : .63f) * Math.Clamp((distance - 2) / 10f, 0, 1);
    }

    internal static Color EchoTint(int pass, float opacity) =>
        (pass == 0 ? new Color(83, 64, 247) : new Color(22, 14, 47)) * opacity;

    // Wisps skim the ground, then unravel toward the ankles. No real light source.
    internal static void Shade(Vector2 center, int tick, float gravity, float speed)
    {
        Vector2 at = Snap(center) + new Vector2(0, 19 * gravity);
        float drift = Math.Clamp(speed * .68f, -13f, 13f);
        Block(at, 32, 4, Obsidian * .6f);
        for (int i = 0; i < 11; i++) {
            int period = 36 + i % 4 * 7;
            float t = (tick + i * 23) % period / (float)period;
            float f = MathF.Sin(t * MathHelper.Pi);
            float side = i % 2 == 0 ? -1 : 1;
            float x = side * (7 + t * 13 + 3 * MathF.Sin(t * 6 + i)) - drift * t;
            float y = -(5 + (i % 3) * 6) * t * gravity;
            Vector2 p = at + new Vector2(Step(x), Step(y));
            int w = t < .4f ? 12 : t < .73f ? 8 : 4;
            Block(p, w + 4, 8, new Color(43, 22, 73) * (.35f * f));
            Block(p, w, 4, Obsidian * (.94f * f));
            Block(p + new Vector2(2 * side, -2 * gravity), w - 2, 2,
                new Color(92, 57, 147) * (.68f * f));
            if ((i & 1) == 0)
                Block(p + new Vector2(0, -Step(t * 19) * gravity), 2, 2,
                    new Color(141, 95, 184) * (.8f * f));
        }
    }

    // Soft bands under the sharp metal edge. Keep the game sprite batch in AlphaBlend.
    internal static void LightBand(Vector2 at, int width, int height, Color tint, float strength)
    {
        var light = new Color(tint.R, tint.G, tint.B, (byte)110);
        Block(at, width + 6, height + 6, light * (.09f * strength));
        Block(at, width, height, light * (.22f * strength));
    }

    internal static void Aura(Vector2 center, int level, int tick, float opacity, bool orbit = true)
    {
        if (level < 4 || opacity < .05f) return;
        var at = Snap(center);
        float pulse = .5f + .5f * MathF.Sin(tick * .0698f);
        float strength = (.38f + .25f * (level - 4)) * (.75f + pulse * .25f) * opacity;
        int width = 19 + (level - 4) * 3;
        int height = width + 9;
        // Copper at the shoulders blends into deep teal around the greaves.
        for (int row = -height; row <= height; row += 2) {
            float u = row / (float)height;
            int half = Step(width * MathF.Sqrt(Math.Max(0, 1 - u * u)));
            Color tint = Color.Lerp(Copper, Teal, Math.Clamp(.5f + u, 0, 1));
            Vector2 p = at + new Vector2(0, row);
            for (int k = 0; k < 4; k++) {
                int w = half - 4 * k + 5;
                if (w <= 0) break;
                Block(p, 2 * w, 2, new Color(tint.R, tint.G, tint.B, (byte)124) *
                    (strength * (.055f + k * .071f) * (1f - u * u)));
            }
        }
        if (level == 4) return;

        int motes = level == 6 ? 12 : 6;
        for (int i = 0; i < motes; i++) {
            int period = 37 + i % 4 * 5;
            float progress = ((tick + 31 * i) % period) / (float)period;
            float speed = i * 1.37f + progress * 4f;
            float x = (i % 2 == 0 ? 1 : -1) * (14 + 7 * progress + MathF.Sin(speed) * 4);
            Vector2 p = at + new Vector2(Step(x), Step(21 - progress * 55));
            float fade = MathF.Sin(progress * MathHelper.Pi) * opacity;
            Color tint = i % 3 == 0 ? Teal : Hot;
            Block(p, 4, 6, tint * (.24f * fade));
            Block(p, 2, 2, tint * fade);
            if (i % 4 == 1 && progress is > .38f and < .58f) Block(p, 6, 2, EmberCore * fade);
        }
        if (level < 6 || !orbit) return;

        // Short revolving arcs leave open space above the head and at the feet.
        for (int side = 0; side < 2; side++) {
            for (int j = 0; j < 22; j++) {
                float f = j / 21f;
                float a = tick * .023f + side * MathHelper.Pi - f * 1.72f;
                Vector2 off = Unit(a) * new Vector2(25 + pulse * 2, 32 + pulse * 2);
                Vector2 p = at + new Vector2(Step(off.X), Step(off.Y));
                Color c = side == 0 ? Copper : Teal;
                float fade = (1 - f) * strength;
                Block(p, 4, 4, c * (.28f * fade));
                Block(p, 2, 2, Color.Lerp(c, side == 0 ? Hot : Foam, 1 - f) * fade);
                if (j == 0) {
                    LightBand(p, 6, 6, c, .9f * strength);
                    Block(p, 4, 2, (side == 0 ? EmberCore : Foam) * strength);
                }
            }
        }
    }
}

// Cache the real path, including falling, jumps, collision and direction changes.
// Drawing the wake after braking never extends the melee collision or immunity time.
internal sealed class DashWake
{
    // Native dashes have a variable duration. Keep only the last eight segments.
    private readonly Vector2[] path = new Vector2[WarlockState.Capacity + 3];
    private int count, age, direction, power, step;
    private int TailTime => 4 + power;
    internal bool Active => count > 1 && age < TailTime;

    internal void Update()
    {
        if (count > 0 && ++age >= TailTime) count = 0;
    }

    internal void Record(Vector2 center, Vector2 move, int dir, int charge, bool start)
    {
        if (start || count == 0 || direction != dir || Vector2.DistanceSquared(center, path[count - 1]) > 48 * 48) {
            count = 1;
            path[0] = move.LengthSquared() <= 48 * 48 ? center - move : center;
            power = charge;
            direction = dir;
            step = 0;
        }
        if (count == path.Length) {
            Array.Copy(path, 1, path, 0, path.Length - 1);
            count--;
        }
        path[count++] = center;
        step++;
        age = 0;
    }

    internal void Draw(Vector2 camera)
    {
        if (!Active) return;
        float fade = 1f - age / (float)TailTime;
        float charge = power / (float)WarlockState.Capacity;
        float phase = (step + age) * .48f;
        int segments = Math.Min(count - 1, 2 + power);
        for (int i = 0; i < segments; i++) {
            Vector2 a = path[count - 1 - i] - camera;
            Vector2 b = path[count - 2 - i] - camera;
            int n = Math.Clamp((int)MathF.Ceiling(Vector2.Distance(a, b) / 4), 1, 9);
            for (int j = 0; j < n; j++) {
                float t = (i + j / (float)n) / segments;
                float envelope = fade * (1 - t);
                Vector2 point = Vector2.Lerp(a, b, j / (float)n);
                float crest = MathF.Sin(phase - t * 7.2f);
                float y = MathF.Round(crest * (2 + charge * 5) * (1 - t));
                float size = envelope * charge;
                if (power >= 3) {
                    WarlockFx.LightBand(point, 6, 6 + (int)(18 * size), WarlockFx.Copper, size);
                    WarlockFx.Block(point, 6, 2, WarlockFx.EmberCore * (.66f * size));
                }
                // Two trails braid together behind the player, tapering at the old end.
                for (int side = -1; side <= 1; side += 2) {
                    Vector2 p = point + new Vector2(0, side * (y + (4 + 7 * charge) * (1 - t)));
                    Color c = side < 0 ? WarlockFx.Teal : WarlockFx.Copper;
                    Color hot = side < 0 ? WarlockFx.Foam : WarlockFx.EmberCore;
                    float alpha = envelope * (.26f + .74f * charge);
                    WarlockFx.Block(p, 6, size > .42f ? 8 : 4, c * (.57f * alpha));
                    WarlockFx.Block(p, 5, size > .72f ? 4 : 2, Color.Lerp(c, hot, size) * alpha);
                    if (power == 6 && (j + i * 3 + age) % 5 < 3)
                        WarlockFx.Block(p + new Vector2(0, side * (8 + y)), 5, 2, c * (.8f * alpha));
                }
            }
        }
    }
}
