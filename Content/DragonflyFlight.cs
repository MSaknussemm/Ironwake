using System;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;

namespace Ironwake.Content;

// ai[0] is the locked launch angle, ai[1] the wing's lane, ai[2] the move.
// Spawning on the owner avoids a second copy of the flock on every client.
public sealed class DragonflySpirit : DragonflyRatio
{
    private float Lane => Projectile.ai[1];
    private int Variant => (int)Projectile.ai[2];
    private bool Rush => Variant == 2;
    private Vector2 offset;
    private int age;
    private bool forward;
    private float damagingFraction;
    private const int Lifetime = 69;
    private const float SpeedMultiplier = 1.25f;
    protected override int NormalDivisor => 200;
    protected override int BossDivisor => 1000;

    public override void SetDefaults()
    {
        Setup(8, 8);
        Projectile.penetrate = 4;
        Projectile.timeLeft = Lifetime;
        Projectile.tileCollide = Projectile.ignoreWater = true;
    }

    public override void SendExtraAI(BinaryWriter writer)
    {
        writer.Write((byte)age);
        writer.Write(offset.X);
        writer.Write(offset.Y);
    }

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        age = reader.ReadByte();
        Projectile.timeLeft = Math.Min(Projectile.timeLeft, Math.Max(1, Lifetime - age));
        offset = new Vector2(reader.ReadSingle(), reader.ReadSingle());
    }

    public override bool? CanDamage() => forward ? null : false;

    public override void AI()
    {
        if (age == 0) offset = Projectile.velocity;
        Vector2 axis = Projectile.ai[0].ToRotationVector2();
        Vector2 side = new(-axis.Y, axis.X);
        float start = Vector2.Dot(offset, side);
        float speed = SpeedMultiplier * ((Rush ? 37f : 16f) - Math.Abs(Lane) * 2.5f);
        float length = Rush ? 24f : 18f;
        float up = Math.Abs(axis.X) < .15f ? 0 : MathF.Sign(axis.X);
        float Sway(int tick)
        {
            float t = Math.Clamp(tick / length, 0, 1);
            float bend = (6 * Lane - 12 * up) * MathF.Sin(t * MathHelper.Pi);
            return MathHelper.SmoothStep(start, Lane * 13 - 3 * up, t) + bend +
                Math.Max(0, tick - length) * (Lane - up) * 1.4f + 2.2f * MathF.Sin(.41f * tick + Lane * 2);
        }
        float dx = speed * MathHelper.SmoothStep(.26f, 1f, Math.Min(age / 7f, 1));
        Projectile.velocity = axis * dx + side * (Sway(age + 1) - Sway(age));
        offset += axis * dx;
        // On the crossing tick only the part in front of the launch point
        // may damage enemies. Preserve the swept test for fast rush projectiles.
        float ahead = Vector2.Dot(offset, axis);
        forward = ahead >= 0;
        damagingFraction = Math.Clamp(ahead / dx, 0f, 1f);
        Projectile.rotation = Projectile.velocity.ToRotation();
        age++;
    }

    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox) =>
        forward && MaceGeometry.Sweep(Projectile.Center - Projectile.velocity * damagingFraction,
            Projectile.Center, 4, targetHitbox);

    public override bool PreDraw(ref Color lightColor)
    {
        DragonflyFx.Phantom(Projectile.Center, Projectile.velocity, age, Lane, Projectile.timeLeft);
        return false;
    }
}
