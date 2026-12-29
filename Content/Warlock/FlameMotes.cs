using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using static Ironwake.Content.Warlock.WarlockFx;

namespace Ironwake.Content.Warlock;

// Keep vanilla torch motion, lifetime and random frames, with shadowflame's silhouette.
public sealed class EmberDust : ModDust
{
    public override string Texture => string.Empty; // TextureAssets.Dust

    public override void SetStaticDefaults() => UpdateType = DustID.Torch;

    public override void OnSpawn(Dust dust)
    {
        dust.frame.X = DustID.Shadowflame * 10;
        dust.noGravity = dust.noLight = true;
    }

    public override Color? GetAlpha(Dust dust, Color lightColor)
    {
        float glow = Math.Clamp(1.65f - dust.scale, 0f, 1f);
        float opacity = Math.Clamp(dust.scale * 1.8f, 0, 1);
        if (dust.customData is Player p) {
            // Even a drifting tongue can cross the eyes when the player changes direction.
            Vector2 local = dust.position - p.MountedCenter;
            local.Y = (local.Y - p.gfxOffY) * p.gravDir;
            float face = Vector2.DistanceSquared(local, new Vector2(4 * p.direction, -13));
            float chest = Vector2.DistanceSquared(local, new Vector2(2 * p.direction, 1));
            opacity *= Math.Min(Math.Clamp(face / 180f, .09f, 1f), Math.Clamp(chest / 100f, .38f, 1f));
        }
        return Color.Lerp(new Color(52, 10, 85, 220), new Color(208, 88, 249, 192), glow)
            * opacity;
    }
}

// Smoke expands and loses opacity above the flames, independent of the flame lifetime.
public sealed class EmberSmoke : ModDust
{
    public override string Texture => string.Empty;

    public override void OnSpawn(Dust dust)
    {
        dust.frame.X = DustID.Smoke * 10;
        dust.noGravity = dust.noLight = true;
        dust.alpha = 0;
        dust.rotation = Main.rand.NextFloat(MathHelper.TwoPi);
    }

    public override bool Update(Dust dust)
    {
        dust.position += dust.velocity;
        dust.velocity.X = dust.velocity.X * .96f + MathF.Sin(dust.rotation * 2f) * .017f;
        dust.velocity.Y *= .988f;
        dust.rotation += .024f;
        dust.scale += .022f;
        dust.alpha += 6;
        if (dust.alpha >= 255) dust.active = false;
        return false;
    }

    public override Color? GetAlpha(Dust dust, Color lightColor)
    {
        float age = Math.Clamp(dust.alpha / 255f, 0, 1);
        float opacity = Math.Clamp(age * 6, 0, 1) * (1 - age) * (1 - .55f * age);
        return Color.Lerp(new Color(10, 7, 15, 202), new Color(38, 31, 49, 102), age) * opacity;
    }
}

internal static class FlameMotes
{
    // All three emitters use the same vanilla torch physics, frame selection and colors.
    internal static Dust Fire(Vector2 at, Vector2 velocity, float scale, Player wearer = null)
    {
        var dust = Dust.NewDustPerfect(at, ModContent.DustType<EmberDust>(), velocity, Scale: scale);
        if (wearer != null && dust.active) dust.customData = wearer;
        return dust;
    }

    internal static Dust Smoke(Vector2 at, Vector2 velocity, float gravity = 1f)
    {
        var rise = new Vector2(Main.rand.NextFloat(-.42f, .42f), -gravity * Main.rand.NextFloat(1.24f, 1.75f));
        return Dust.NewDustPerfect(at, ModContent.DustType<EmberSmoke>(), velocity * .18f + rise,
            Scale: Main.rand.NextFloat(1.08f, 1.56f));
    }

    private static Vector2 Rise(Vector2 velocity, float gravity = 1f) =>
        velocity * .36f + new Vector2(Main.rand.NextFloat(-.44f, .44f), -gravity * Main.rand.NextFloat(1.42f, 2.55f));

    internal static void Burn(Player p, int age, float heat)
    {
        Vector2 center = p.MountedCenter + new Vector2(0, p.gfxOffY);
        if (age % 4 == 0) {
            float side = age % 12 == 0 ? p.direction : -p.direction;
            Smoke(center + new Vector2(side * 11, -9 * p.gravDir), p.velocity, p.gravDir);
        }
        // Focus the burn on the back shoulder, sleeves and hem. Leave the copper readable.
        int count = Main.rand.NextFloat() < heat ? 4 : 3;
        for (int i = 0; i < count; i++) {
            bool hem = i == 2;
            float side = i == 1 ? p.direction : -p.direction;
            float x = hem ? Main.rand.NextFloat(-9, 8) : Main.rand.NextFloat(6, 12);
            float y = hem ? Main.rand.NextFloat(10, 19) : Main.rand.NextFloat(-11, 7);
            Vector2 at = center + new Vector2(side * x, y * p.gravDir);
            Fire(at, Rise(p.velocity, p.gravDir), Main.rand.NextFloat(1.06f, i == 0 ? 1.6f : 1.34f), p);
        }
    }

    internal static void Scorch(Vector2 center, Vector2 size, Vector2 velocity, int limit)
    {
        int count = Math.Clamp((int)((size.X + size.Y) / 50f) + 1, 1, Math.Min(5, limit));
        float scale = Math.Clamp((size.X + size.Y) / 82f, .85f, 1.15f);
        for (int i = 0; i < count; i++) {
            // Distribute ignitions across the hitbox, including the lower half of the sprite.
            float u = (i + Main.rand.NextFloat()) / count - .5f;
            float y = Math.Abs(u) < .16f ? Main.rand.NextFloat(-.42f, -.12f) : Main.rand.NextFloat(-.37f, .43f);
            Vector2 at = center + new Vector2(u * size.X * .94f, y * size.Y);
            Fire(at, Rise(velocity), scale * Main.rand.NextFloat(1.06f, 1.45f));
        }
        if (Main.rand.Next(4) == 0)
            Smoke(center + new Vector2(Main.rand.NextFloat(-.35f, .35f) * size.X, -.34f * size.Y), velocity);
    }

}

// Vanilla dust moves in world coordinates. Carry the boundary with the caster while
// leaving the torch motion and smoke rise relative to the actual damage radius.
internal sealed class FlameRing
{
    private readonly List<Dust> particles = new(1024);
    private readonly object tag = new();
    private Vector2 previous;

    private void Track(Dust dust)
    {
        if (!dust.active) return;
        dust.customData = tag;
        particles.Add(dust);
    }

    internal void Clear()
    {
        foreach (var dust in particles) {
            if (dust.customData != tag) continue;
            dust.active = false;
            dust.customData = null;
        }
        particles.Clear();
    }

    internal void Update(Vector2 center, Vector2 viewOffset, Vector2 halfView)
    {
        const int radius = WarlockState.FlameRadius;
        float reach = halfView.Length() + 64;
        float d = viewOffset.Length();
        if (MathF.Abs(d - radius) > reach) {
            Clear();
            return;
        }

        Vector2 shift = center - previous;
        previous = center;
        int alive = 0;
        for (int i = 0; i < particles.Count; i++) {
            Dust dust = particles[i];
            // NewDust resets customData when reusing a slot, even in the same frame.
            if (!dust.active || dust.customData != tag) continue;
            dust.position += shift;
            particles[alive++] = dust;
        }
        particles.RemoveRange(alive, particles.Count - alive);

        // Emit only along the arc intersecting this viewport.
        float arc = d < 1f ? MathHelper.Pi : MathF.Acos(Math.Clamp(
            (d*d + radius*radius - reach*reach) / (2f*d*radius), -1, 1));
        float mid = MathF.Atan2(viewOffset.Y, viewOffset.X);
        int count = Math.Clamp((int)MathF.Ceiling(2 * arc * radius / 62f), 1, 36);
        for (int i = 0; i < count; i++) {
            float angle = mid - arc + (i + Main.rand.NextFloat()) * 2f * arc / count;
            Vector2 ray = Unit(angle);
            Vector2 radial = ray * radius;
            Vector2 delta = radial - viewOffset;
            if (MathF.Abs(delta.X) > halfView.X + 64 || MathF.Abs(delta.Y) > halfView.Y + 64) continue;
            Vector2 at = center + radial;
            Vector2 drift = new(ray.X * Main.rand.NextFloat(.25f, 1.3f) + Main.rand.NextFloat(-.23f, .23f),
                -Main.rand.NextFloat(.6f, 2.15f));
            Track(FlameMotes.Fire(at, drift, Main.rand.NextFloat(1.22f, 1.74f)));
            if (Main.rand.Next(22) == 0) Track(FlameMotes.Smoke(at, Vector2.Zero));
        }
    }
}
