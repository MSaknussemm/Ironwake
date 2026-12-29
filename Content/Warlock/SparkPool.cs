using System;
using Microsoft.Xna.Framework;

namespace Ironwake.Content.Warlock;

// Client-side, fixed storage. Never allocate a networked projectile for a single spark.
internal sealed class SparkPool
{
    private struct Spark
    {
        internal Vector2 Position, Velocity;
        internal Color Tint;
        internal int Time, Life;
        internal float Gravity;
    }

    private readonly Spark[] sparks = new Spark[768];
    private readonly Random random = new();
    private static readonly Color DeepTeal = WarlockFx.DeepTeal;
    private static readonly Color TealCore = new(72, 113, 131);
    private int count, cursor;
    internal bool Empty => count == 0;
    internal void Clear() => count = cursor = 0;
    private float Roll(float a, float b) => a + (b - a) * random.NextSingle();

    private void Emit(Vector2 at, Vector2 velocity, Color tint, int life, float gravity)
    {
        int index = count < sparks.Length ? count++ : cursor++ % sparks.Length;
        sparks[index] = new Spark { Position = at, Velocity = velocity, Time = life, Life = life,
            Tint = tint, Gravity = gravity };
    }

    internal void Dash(Vector2 center, Vector2 move, int direction, int power, bool start)
    {
        float speed = Math.Clamp(Math.Abs(move.X), 6, 24);
        if (move.LengthSquared() > 42 * 42) move = new Vector2(direction * speed, 0);
        int amount = start ? 9 + 3 * power : 4 + power;
        for (int i = 0; i < amount; i++) {
            float height = Roll(-17, 17);
            Vector2 source = center - move * Roll(.1f, 1f) + new Vector2(-direction * Roll(3, 10), height);
            float spread = start ? 1.8f + .29f * power : .86f + .14f * power;
            Vector2 velocity = new(-direction * speed * Roll(.09f, .42f),
                height * .07f + Roll(-spread, spread) - move.Y * .1f);
            // Keep copper and deep teal together, even on the uncharged dash.
            bool teal = power == 0 ? (i % 5 < 3) : (i % 5 < 2);
            Color tint = teal ? DeepTeal : i % 4 == 3 ? WarlockFx.Hot : WarlockFx.Copper;
            Emit(source, velocity, tint, random.Next(8, 15) + power, i % 4 == 0 ? .14f : .025f);
        }
    }

    // A hot shower at the cut, then short fans of falling metal as it consumes shots.
    internal void Forge(Vector2 center, int age)
    {
        int amount = age == 0 ? 30 : age % 9 == 0 ? 9 : 1;
        float angle = age * .18f;
        for (int i = 0; i < amount; i++) {
            float a = age == 0 ? Roll(0, MathHelper.TwoPi) : angle + Roll(-.42f, .42f);
            Vector2 dir = WarlockFx.Unit(a);
            Vector2 start = age < 8 ? new Vector2(.4f, -1f) * Roll(-32, 32) : dir * Roll(15, 26);
            Vector2 velocity = dir * Roll(4f, 11f) - Vector2.UnitY * Roll(.2f, 2.2f);
            Emit(center + start, velocity, i % 3 == 1 ? WarlockFx.Hot : WarlockFx.Copper, random.Next(13, 24), .26f);
        }
    }

    internal void Impact(Vector2 center, Vector2 normal, int amount)
    {
        float angle = MathF.Atan2(normal.Y, normal.X);
        for (int i = 0; i < amount; i++) {
            Vector2 dir = WarlockFx.Unit(angle + Roll(-1.26f, 1.26f));
            Emit(center, dir * Roll(2f, 7f) - new Vector2(0, 1.5f),
                i % 4 == 0 ? DeepTeal : WarlockFx.Copper, random.Next(9, 17), .21f);
        }
    }

    internal void Update()
    {
        for (int i = count - 1; i >= 0; i--) {
            ref Spark s = ref sparks[i];
            if (--s.Time <= 0) {
                sparks[i] = sparks[--count];
                continue;
            }
            s.Position += s.Velocity;
            // The initial jet travels straight, then heavier flecks arc down as they cool.
            float drag = s.Time > .72f * s.Life ? .964f : .88f;
            s.Velocity.X *= drag;
            s.Velocity.Y = s.Velocity.Y * .95f + s.Gravity * (s.Time > .72f * s.Life ? .22f : 1f);
        }
    }

    internal void Draw(Vector2 camera)
    {
        for (int i = 0; i < count; i++) {
            ref Spark s = ref sparks[i];
            Vector2 p = s.Position - camera;
            float life = s.Time / (float)s.Life;
            float brightness = life * (2f - life);
            float stretch = .45f + life * 1.2f;
            int steps = Math.Clamp((int)(s.Velocity.Length() * stretch * .65f), 1, 10);
            Color core = s.Tint == DeepTeal ? TealCore :
                s.Tint == WarlockFx.Foam ? WarlockFx.Foam : new Color(255, 236, 190);
            if (life > .5f)
                WarlockFx.Block(p, 6, 6, s.Tint * (.17f * brightness));
            for (int j = steps; j >= 1; j--) {
                float t = j / (float)steps;
                Vector2 tail = p - s.Velocity * t * stretch;
                WarlockFx.Block(tail, 2, 2, Color.Lerp(s.Tint, core, (1 - t) * life) * (brightness * (1 - t * .7f)));
            }
            WarlockFx.Block(p, life > .77f ? 4 : 2, 2, Color.Lerp(s.Tint, core, life * life) * brightness);
        }
    }
}
