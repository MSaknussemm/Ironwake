using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;

namespace Ironwake.Content;

internal static class MaceFx
{
    private static readonly Color Violet = new(167, 108, 245);
    private static readonly Color Lilac = new(232, 197, 255);
    private static readonly Color Ink = new(20, 16, 38);

    public static void Spark(Vector2 pos, Vector2 v, bool blue, float size)
    {
        if (Main.dedServ)
            return;
        Dust d = Dust.NewDustPerfect(pos, blue ? DustID.PurpleTorch : DustID.Shadowflame, v, 40, default, size);
        d.noGravity = d.noLight = true;
    }

    public static void Burst(Vector2 center, int count, float speed)
    {
        for (int i = 0; i < count; i++) {
            Vector2 dir = (i * MathHelper.TwoPi / count + Main.rand.NextFloat(-0.12f, 0.12f)).ToRotationVector2();
            Spark(center + dir * 4, dir * speed * Main.rand.NextFloat(0.5f, 1.2f), i % 3 == 0,
                Main.rand.NextFloat(0.9f, 1.5f));
        }
    }

    public static void Meter(Vector2 topLeft, float fraction, float timeLeft)
    {
        Texture2D pixel = TextureAssets.MagicPixel.Value;
        for (int i = 0; i < 5; i++) {
            int x = (int)topLeft.X + 7 * i, y = (int)topLeft.Y;
            float part = Math.Clamp(5 * fraction - i, 0, 1);
            Main.spriteBatch.Draw(pixel, new Rectangle(x - 1, y - 1, 7, 6), MaceGeometry.Pixel, Ink * 0.94f);
            Main.spriteBatch.Draw(pixel, new Rectangle(x, y, 5, 4), MaceGeometry.Pixel, new Color(73, 65, 99));
            if (part > 0) {
                int width = (int)Math.Ceiling(part * 5);
                Main.spriteBatch.Draw(pixel, new Rectangle(x, y, width, 4), MaceGeometry.Pixel, fraction >= 1 ? Lilac : Violet);
                Main.spriteBatch.Draw(pixel, new Rectangle(x, y, width, 1), MaceGeometry.Pixel, Color.White * 0.75f);
            }
        }
        if (timeLeft < 1f && timeLeft > 0f) {
            int length = Math.Clamp((int)MathF.Ceiling(33 * timeLeft), 1, 33);
            var track = new Rectangle((int)topLeft.X, (int)topLeft.Y + 6, 33, 2);
            Main.spriteBatch.Draw(pixel, track, MaceGeometry.Pixel, Ink);
            track.Width = length;
            Main.spriteBatch.Draw(pixel, track, MaceGeometry.Pixel, timeLeft < .25f ? Lilac : Violet);
        }
    }

    public static void BraceRing(Vector2 at, float fraction)
    {
        const float radius = 25f;
        float start = -MathHelper.PiOver2;
        Arc(at, radius, start, MathHelper.TwoPi, Ink * .76f, 3f);
        Arc(at, radius, start, MathHelper.TwoPi * fraction, fraction < 1f ? Violet : Lilac, 1.8f);
        if (fraction >= 1f) {
            float phase = Main.GameUpdateCount % 120 * MathHelper.TwoPi / 120f;
            for (int i = 0; i < 4; i++) {
                Vector2 axis = (phase + i * MathHelper.PiOver2).ToRotationVector2();
                Line(at + axis * (radius - 2), at + axis * (radius + 4), Lilac, 2f);
            }
        }
    }

    private static void Line(Vector2 a, Vector2 b, Color c, float thickness)
    {
        Vector2 d = b - a;
        if (d.LengthSquared() < 0.001f || thickness <= 0f)
            return;
        Main.EntitySpriteDraw(TextureAssets.MagicPixel.Value, a - Main.screenPosition, MaceGeometry.Pixel, c,
            d.ToRotation(), new Vector2(0, 0.5f), new Vector2(d.Length() + 0.6f, thickness), SpriteEffects.None);
    }

    // One-texel strokes prevent the full height of MagicPixel bleeding across the scene.
    private static void Arc(Vector2 at, float r, float start, float sweep, Color color, float width)
    {
        float span = MathF.Abs(sweep);
        if (r < 1 || width <= 0 || color.A == 0 || span * r < .032f) return;

        // Keep the small rings' old spacing. On large rings a chord may deviate
        // by up to 0.2 pixels, so the segment count grows with sqrt(radius).
        float density = MathF.Max(5f / MathHelper.TwoPi, MathF.Min(r / 9f, MathF.Sqrt(r / 1.6f)));
        int count = Math.Clamp((int)MathF.Ceiling(span * density), 1, 260);
        float step = sweep / count;
        float angle = start + step * .5f + MathF.CopySign(MathHelper.PiOver2, step);
        float chord = 2f * r * MathF.Sin(MathF.Abs(step) * .5f);
        var size = new Vector2(chord + .6f, width);
        var origin = new Vector2(0, .5f);
        var pixel = TextureAssets.MagicPixel.Value;
        Vector2 center = at - Main.screenPosition;
        Vector2 offset = start.ToRotationVector2() * r;
        var (sin, cos) = MathF.SinCos(step);
        for (int i = 0; i < count; i++) {
            Main.EntitySpriteDraw(pixel, center + offset, MaceGeometry.Pixel, color,
                angle + i * step, origin, size, SpriteEffects.None);
            offset = new Vector2(offset.X * cos - offset.Y * sin, offset.X * sin + offset.Y * cos);
        }
    }

    // Local x runs along the ring. Local y points outside it. A different
    // stroke sequence in each quadrant keeps the inscription legible in motion.
    private static void Sigil(Vector2 center, Vector2 axis, int glyph, float size, Color color)
    {
        Vector2 side = new(-axis.Y, axis.X);
        Vector2 Point(float x, float y) => center + (x * side + y * axis) * size;
        void Mark(float x, float y, float u, float v) =>
            Line(Point(x, y), Point(u, v), color, 1.55f * size);
        switch (glyph % 4) {
            case 0:
                Mark(0, 4, 3, 0); Mark(3, 0, 0, -4);
                Mark(0, -4, -3, 0); Mark(-3, 0, 0, 4);
                Mark(0, 1, 0, -1); break;
            case 1:
                Mark(0, -4, 0, 4); Mark(-3, 1, 0, 4);
                Mark(3, 1, 0, 4); Mark(-2, -1, 2, -1); break;
            case 2:
                Mark(-3, 4, 3, -4); Mark(3, 4, -3, -4);
                Mark(3, 4, 3, 1); Mark(-3, -4, -3, -1); break;
            default:
                Mark(-3, 3, 1, 1); Mark(1, 1, -1, -1);
                Mark(-1, -1, 3, -3); Mark(0, 4, 0, 2); Mark(0, -4, 0, -2); break;
        }
    }

    public static void Mantle(Vector2 at, float radius, float angle, float fade)
    {
        float s = radius / 62f, inner = radius - 16 * s;
        Arc(at, radius - 8*s, 0, MathHelper.TwoPi, new Color(58, 14, 103) * (.58f * fade), 15*s);
        Arc(at, inner, 0, MathHelper.TwoPi, new Color(122, 48, 239) * (.74f * fade), 4*s);
        Arc(at, inner, 0, MathHelper.TwoPi, Violet * fade, 1.4f*s);
        Arc(at, radius - 1.4f*s, 0, MathHelper.TwoPi, new Color(151, 56, 255) * fade, 3.7f*s);
        Arc(at, radius, 0, MathHelper.TwoPi, Lilac * fade, 1.55f*s);
        const int count = 12;
        for (int i = 0; i < count; i++) {
            float a = angle + MathHelper.TwoPi * i / count;
            Vector2 axis = a.ToRotationVector2();
            float shine = .5f + .5f * MathF.Cos(a * 3f + angle);
            Color ink = Color.Lerp(new Color(185, 126, 255), Color.White, shine) * fade;
            Sigil(at + axis * (radius + inner) * .5f, axis, i, s, ink);
            Vector2 mid = (a + MathHelper.Pi / count).ToRotationVector2();
            float r = (radius + inner) * .5f;
            Line(at + mid * (r - 1.1f*s), at + mid * (r + 1.1f*s), Violet * fade, 2.2f*s);
        }
    }

    public static void Shock(Vector2 at, float radius, int age, int half, bool heavy)
    {
        if (age >= RamRules.RecoveryTicks) return;
        float fade = 1 - RamRules.Smooth((age - 7) / 11f);
        float sweep = half == 0 ? MathHelper.TwoPi : -half * MathHelper.Pi;
        float w = heavy ? 1.35f : 1f;
        Arc(at, radius - 5*w, 0, sweep, new Color(79, 23, 172) * (.53f * fade), 12*w);
        Arc(at, radius - 2*w, 0, sweep, new Color(165, 67, 255) * (.95f * fade), 5*w);
        Arc(at, radius, 0, sweep, Lilac * fade, 1.7f*w);
        int sectors = half == 0 ? 16 : 10;
        for (int i = 0; i < sectors; i++) {
            float t = (i + .26f + (i * 3 % 7) * .072f) / sectors;
            Vector2 dir = (sweep * t).ToRotationVector2();
            Vector2 side = new(-dir.Y, dir.X);
            float tail = radius * (.72f + (i * 7 % 5) * .034f);
            float span = (.2f + (i * 11 % 7) * .11f) / sectors;
            Arc(at, tail, sweep * (t - span * .5f), sweep * span, Violet * (.62f * fade), 2*w);
            if (i % 3 == 1) {
                Arc(at, radius - 3*w, sweep * (t - .23f / sectors), sweep * .43f / sectors,
                    Lilac * (.84f * fade), 2.3f*w);
            } else {
                Vector2 shard = at + dir * (tail + (radius - tail) * .32f);
                Line(shard - dir * (4 + i % 5) + side * (i % 2 == 0 ? 3 : -3),
                    shard, Lilac * (.78f * fade), 1.6f*w);
            }
        }
    }

    public static void Fissure(Rectangle cell, int elapsed, int index)
    {
        Vector2 foot = new(cell.Center.X, cell.Bottom - 1);
        float fade = 1 - elapsed / 8f;
        float height = Math.Min(cell.Height - 1, 47 - Math.Abs(index * 7 % 12)) * fade;
        int outward = index < 0 ? -1 : 1;
        Vector2 tip = foot + new Vector2(outward * 6, -height);
        Vector2 kink = foot + new Vector2(-outward * 3, -height * .46f);
        Line(foot - Vector2.UnitX * 8, foot + Vector2.UnitX * 8, Violet * fade, 4);
        Line(foot, kink, new Color(54, 21, 91) * fade, 13 * fade);
        Line(kink, tip, Violet * fade, 6 * fade);
        Line(foot, kink, Lilac * fade, 5 * fade);
        Line(kink, tip, Color.White * fade, 2 * fade);
        Vector2 shard = foot + new Vector2(-outward * 6, -height * .7f);
        Line(shard, shard + new Vector2(outward * 2, -height * .17f), Violet * fade, 3 * fade);
    }

    public static void Streak(Vector2[] trail, int count, bool charged)
    {
        Color edge = charged ? Lilac : Violet;
        for (int i = 1; i < count; i++) {
            if (!MaceGeometry.Continuous(trail[i - 1], trail[i]))
                break;
            float strength = 1f - (float)i / count;
            Line(trail[i - 1], trail[i], edge * (0.26f * strength), 15f * strength);
            Line(trail[i - 1], trail[i], edge * (0.78f * strength), 3f * strength + 1);
        }
    }

}
