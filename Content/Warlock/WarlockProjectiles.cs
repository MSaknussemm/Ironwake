using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using static Ironwake.Content.AttackTargets;

namespace Ironwake.Content.Warlock;

// Owner-created projectiles carry the visual events to nearby players.
public abstract class WarlockEffect : ModProjectile
{
    public override string Texture => "Terraria/Images/MagicPixel";
    protected abstract int Duration { get; }
    protected int Age => Duration - Projectile.timeLeft;
    protected Player Caster => Main.player[Projectile.owner];
    internal bool HasCaster => (uint)Projectile.owner < Main.maxPlayers && Caster.active && !Caster.dead && !Caster.ghost;
    protected Vector2 At => Projectile.Center - Main.screenPosition;

    public override void SetDefaults()
    {
        Projectile.width = Projectile.height = 2;
        Projectile.tileCollide = false;
        Projectile.ignoreWater = true;
        Projectile.penetrate = -1;
        Projectile.timeLeft = Duration;
        Projectile.netImportant = false;
        Projectile.hide = false;
    }

    public override bool ShouldUpdatePosition() => false;
    public override bool? CanDamage() => false;

    internal static bool Touches(Rectangle hitbox, Vector2 point, int radius) =>
        Vector2.DistanceSquared(point, hitbox.ClosestPointInRect(point)) <= radius * radius;

    protected bool Follow()
    {
        if (!HasCaster) {
            Projectile.Kill();
            return false;
        }
        Projectile.Center = Caster.MountedCenter;
        return true;
    }
}

public sealed class CopperWard : WarlockEffect
{
    protected override int Duration => 30;
    public override void SetDefaults()
    {
        base.SetDefaults();
        Projectile.hide = true;
    }

    public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs,
        List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI) => overPlayers.Add(index);

    public override void AI()
    {
        if (!Follow() || Main.dedServ) return;
        if (Age == 0) {
            SoundEngine.PlaySound(SoundID.Item37 with { Pitch = .3f, Volume = .6f }, Projectile.Center);
        }
        Lighting.AddLight(Projectile.Center, new Vector3(.6f, .24f, .08f) * Projectile.timeLeft / Duration);
    }

    public override bool PreDraw(ref Color lightColor)
    {
        WarlockFx.Ward(At, Age / (float)Duration);
        return false;
    }
}

public sealed class BlinkGate : WarlockEffect
{
    protected override int Duration => WarlockState.GateTime;
    internal int Frame { get; private set; }
    internal Vector2 Destination => new(Projectile.ai[0], Projectile.ai[1]);
    internal bool ActiveFor(Player player) => Projectile.active && Projectile.ModProjectile == this &&
        Projectile.owner == player.whoAmI;

    public override void SetStaticDefaults() => ProjectileID.Sets.DrawScreenCheckFluff[Type] = 1400;

    public override void SetDefaults()
    {
        base.SetDefaults();
        Projectile.hide = true;
    }

    public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs,
        List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI) => behindProjectiles.Add(index);

    public override void AI()
    {
        if (!HasCaster) {
            Projectile.Kill();
            return;
        }
        var user = Caster.GetModPlayer<WarlockPlayer>();
        bool owner = Projectile.owner == Main.myPlayer && !Main.dedServ;
        Frame = Age;
        user.Gate = this;
        if (Projectile.ai[2] == 0 && Frame <= WarlockState.Transfer) {
            if (owner && (!user.Equipped || user.State.Charges == 0 || !RamPlayer.CanSlam(Caster))) {
                Projectile.Kill();
                return;
            }
            Projectile.Center = Caster.MountedCenter;
            if (owner && Frame == WarlockState.Transfer) {
                if (!user.CompleteBlink(Destination)) {
                    Projectile.Kill();
                    return;
                }
                // Freeze the entrance in place. Vanilla's teleport message moves the caster.
                Projectile.ai[2] = 1;
                Projectile.netUpdate = true;
            }
        }

        if (Main.dedServ) return;
        if (Frame == 0)
            SoundEngine.PlaySound(SoundID.Item8 with { Pitch = -.56f, Volume = .38f }, Projectile.Center);
        if (Frame < WarlockState.Transfer + 6) Lighting.AddLight(Projectile.Center, .26f, .12f, .07f);
        if (Frame >= WarlockState.ExitOpens) Lighting.AddLight(Destination, .07f, .14f, .18f);
        if (Frame == WarlockState.Transfer) {
            SoundEngine.PlaySound(SoundID.Item8 with { Pitch = .27f, Volume = .4f }, Destination);
            WarlockFx.Burst(Destination, 8, 2f);
        }
    }

    public override void OnKill(int timeLeft)
    {
        var user = Caster.GetModPlayer<WarlockPlayer>();
        if (user.Gate == this) user.Gate = null;
    }

    public override bool PreDraw(ref Color lightColor)
    {
        WarlockFx.Gate(At, Frame, false);
        WarlockFx.Gate(Destination - Main.screenPosition, Frame, true);
        return false;
    }
}

public sealed class AlchemicalRift : WarlockAttack
{
    protected override int Duration => WarlockState.RiftTime;
    private const int Radius = WarlockState.RiftRadius;

    public override void SetDefaults()
    {
        base.SetDefaults();
        // The pulse schedule gates damage. A slice must not block the closing hit.
        Projectile.localNPCHitCooldown = 1;
    }

    public override bool? CanCutTiles() => false;
    public override bool? CanDamage() => HasCaster && WarlockState.RiftDamage(Age) > 0 ? null : false;
    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox) =>
        Touches(targetHitbox, Projectile.Center, Radius);

    // Do not erase stationary hazards, beams, traps, pets or player weapons.
    internal static bool Absorbable(Projectile p) =>
        p.active && p.hostile && !p.friendly && p.damage > 0 && p.velocity.LengthSquared() > .01f &&
        !p.trap && !p.minion && !p.sentry && p.width <= 96 && p.height <= 96 &&
        p.aiStyle is not (ProjAIStyleID.MartianDeathRay or ProjAIStyleID.ThickLaser or
            ProjAIStyleID.HorizontalRay or ProjAIStyleID.MedusaRay or ProjAIStyleID.Hook) &&
        p.type != ProjectileID.PhantasmalDeathray && p.type != ProjectileID.LastPrismLaser;

    public override void AI()
    {
        if (!HasCaster) {
            Projectile.Kill();
            return;
        }
        int damage = WarlockState.RiftDamage(Age);
        if (damage > 0) {
            ResetHits();
            // Generic damage already includes the current charge / Dark Flame multiplier.
            // Rebuild from base each strike so changing life or charges never compounds it.
            Projectile.damage = Math.Max(1, (int)Caster.GetTotalDamage(DamageClass.Generic).ApplyTo(damage));
        }
        Vector2 center = Projectile.Center;
        if (!Main.dedServ) {
            if (Age == 0) SoundEngine.PlaySound(SoundID.Item117 with { Volume = .45f, Pitch = -.55f }, center);
            Lighting.AddLight(center, .09f, .20f, .26f);
            WarlockFx.Infall(center, Age);
            WarlockParticles.Pool.Forge(center, Age);
            if (Age < 7 || Age % 9 == 0) Lighting.AddLight(center, .7f, .28f, .06f);
        }
    }

    public override bool PreDraw(ref Color lightColor)
    {
        WarlockFx.Rift(At, Age, Duration, Radius);
        return false;
    }
}

// NPCs may spawn or remove projectiles. Refresh before each phase and retain the
// projectile snapshot through the final tick, regardless of projectile slot order.
public sealed class RiftSystem : ModSystem
{
    internal readonly List<Vector2> Centers = new();
    private const int Radius = WarlockState.RiftRadius;

    public override void Load() => On_Projectile.Damage += BeforeDamage;
    public override void Unload() => On_Projectile.Damage -= BeforeDamage;

    public override void PreUpdateNPCs() => RefreshCenters();

    private void RefreshCenters()
    {
        Centers.Clear();
        foreach (var p in Main.ActiveProjectiles)
            if (p.ModProjectile is AlchemicalRift { HasCaster: true }) Centers.Add(p.Center);
    }

    public override void OnWorldUnload() => Centers.Clear();
    public override void PostUpdateProjectiles() => Centers.Clear();

    public override void PreUpdateProjectiles()
    {
        RefreshCenters();
        if (Centers.Count == 0) return;
        // Filter each shot once before its AI, even with several overlapping vortices.
        foreach (var shot in Main.ActiveProjectiles)
            if (AlchemicalRift.Absorbable(shot)) Intercept(shot, Vector2.Zero);
    }

    // Terraria calls Damage after tile collision on each sub-update. Inspect the actual
    // displacement, including extraUpdates, before a hit can spend a guard charge.
    private void BeforeDamage(On_Projectile.orig_Damage orig, Projectile shot)
    {
        if (Centers.Count != 0 && AlchemicalRift.Absorbable(shot)) {
            Vector2 travel = shot.oldPosition == Vector2.Zero ? Vector2.Zero : shot.position - shot.oldPosition;
            if (Intercept(shot, travel)) return;
        }
        orig(shot);
    }

    private bool Intercept(Projectile shot, Vector2 travel)
    {
        Rectangle box = shot.Hitbox;
        foreach (Vector2 center in Centers) {
            Vector2 impact = shot.Center;
            if (!WarlockEffect.Touches(box, center, Radius)) {
                if (travel == Vector2.Zero || !Crosses(box, travel, center)) continue;
                // Keep the original impact sparks on the near side of a fast crossing.
                Vector2 start = impact - travel;
                Vector2 dir = Vector2.Normalize(travel);
                float along = Vector2.Dot(center - start, dir);
                float lateral = Vector2.Dot(center - start, new Vector2(-dir.Y, dir.X));
                impact = start + dir * Math.Clamp(along - MathF.Sqrt(Math.Max(0, Radius * Radius - lateral * lateral)), 0, travel.Length());
            }
            if (!Main.dedServ) WarlockParticles.Pool.Impact(impact, impact - center, 9);
            // Kill() can create more hostile shots. Retire the identity only if it
            // still maps to this slot, and stop any remaining updates this tick.
            shot.active = false;
            shot.numUpdates = -1;
            if ((uint)shot.owner <= Main.maxPlayers && (uint)shot.identity < Main.maxProjectiles &&
                Main.projectileIdentity[shot.owner, shot.identity] == shot.whoAmI)
                Main.projectileIdentity[shot.owner, shot.identity] = -1;
            if (Main.netMode == NetmodeID.Server)
                NetMessage.SendData(MessageID.KillProjectile, -1, -1, null, shot.identity, shot.owner);
            return true;
        }
        return false;
    }

    // Test the swept hitbox, not the diagonal's bounding rectangle. With both end
    // boxes outside, the closest approach is along an edge traced by a corner.
    private static bool Crosses(Rectangle box, Vector2 travel, Vector2 center)
    {
        if (center.X < box.Left - Math.Max(0, travel.X) - Radius ||
            center.X > box.Right - Math.Min(0, travel.X) + Radius ||
            center.Y < box.Top - Math.Max(0, travel.Y) - Radius ||
            center.Y > box.Bottom - Math.Min(0, travel.Y) + Radius) return false;
        if (WarlockEffect.Touches(box, center + travel, Radius)) return true;
        float lengthSquared = travel.LengthSquared();
        for (int i = 0; i < 4; i++) {
            var corner = new Vector2((i & 1) == 0 ? box.Left : box.Right, i < 2 ? box.Top : box.Bottom);
            Vector2 offset = corner - center;
            float t = Math.Clamp(Vector2.Dot(offset, travel) / lengthSquared, 0f, 1f);
            if ((offset - travel * t).LengthSquared() <= Radius * Radius) return true;
        }
        return false;
    }
}

public sealed class RiftBinding : GlobalNPC
{
    public override bool PreAI(NPC npc)
    {
        var centers = ModContent.GetInstance<RiftSystem>().Centers;
        if (centers.Count == 0 || !Enemy(npc) || npc.type == NPCID.TargetDummy) return true;

        Vector2 nearest = default;
        float distance = float.MaxValue;
        foreach (Vector2 center in centers) {
            if (!WarlockEffect.Touches(npc.Hitbox, center, WarlockState.RiftRadius)) continue;
            float d = Vector2.DistanceSquared(npc.Center, center);
            // Slot order can differ between peers. Break ties by world coordinates.
            if (d < distance || d == distance &&
                (center.X < nearest.X || center.X == nearest.X && center.Y < nearest.Y)) {
                distance = d;
                nearest = center;
            }
        }
        if (distance == float.MaxValue) return true;
        // Let linked segments follow their own head. Never move a boss via one of its limbs.
        NPC root = Pool(npc);
        if (root != npc || WarlockAttack.BossBody(npc, root)) return true;

        // Suppress steering for this tick only. Keep Terraria's tile collision and
        // accelerate no faster when multiple vortices overlap.
        npc.GravityMultiplier *= 0f;
        npc.velocity = (nearest - npc.Center) * Math.Min(.12f, 2.5f / Math.Max(1f, MathF.Sqrt(distance)));
        return false;
    }
}

// One impact per shared health pool per sweep or pulse, even across worm segments.
public abstract class WarlockAttack : WarlockEffect
{
    private readonly HashSet<int> struck = new();
    protected void ResetHits() => struck.Clear();

    // Some vanilla boss parts have independent life bars without the boss flag.
    internal static bool BossBody(NPC target, NPC root) => IsBoss(target, root) || target.type is
        NPCID.SkeletronHand or NPCID.PrimeCannon or NPCID.PrimeLaser or NPCID.PrimeSaw or NPCID.PrimeVice or
        NPCID.WallofFleshEye or NPCID.TheDestroyerBody or NPCID.TheDestroyerTail or
        NPCID.GolemHead or NPCID.GolemHeadFree or NPCID.GolemFistLeft or NPCID.GolemFistRight or
        NPCID.PlanterasHook or NPCID.PlanterasTentacle or NPCID.MoonLordHead or NPCID.MoonLordHand or
        NPCID.MartianSaucerTurret or NPCID.MartianSaucerCannon or NPCID.MartianSaucerCore or
        NPCID.PirateShipCannon;

    public override void SetDefaults()
    {
        base.SetDefaults();
        Projectile.friendly = true;
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = -1;
        Projectile.DamageType = DamageClass.Generic;
    }

    public override bool? CanHitNPC(NPC target)
    {
        return TryGetHitPool(Projectile, target, out var root) && !struck.Contains(root.whoAmI) ? null : false;
    }

    public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
    {
        var root = Pool(target);
        if (root != null) struck.Add(root.whoAmI);
    }

    public override bool CanHitPvp(Player target) => false;
}

// Visual event only. The owning player's native dash ends it on braking or interruption.
public sealed class WarlockRush : WarlockEffect
{
    protected override int Duration => 180;
    private int Power => Math.Clamp((int)Projectile.ai[1], 0, WarlockState.Capacity);
    private Vector2 previous;

    public override void AI()
    {
        if (!Follow()) return;
        if (Projectile.owner == Main.myPlayer && !Caster.GetModPlayer<WarlockPlayer>().Dashing) {
            Projectile.Kill();
            return;
        }
        int direction = (int)Projectile.ai[0];
        if (Main.dedServ) return;
        if (Age == 0)
            SoundEngine.PlaySound(SoundID.Item74 with { Volume = .32f + .045f * Power,
                Pitch = .35f - Power * .13f }, Caster.Center);
        Vector2 move = Age == 0 ? Caster.velocity : Caster.Center - previous;
        var user = Caster.GetModPlayer<WarlockPlayer>();
        user.Wake ??= new DashWake();
        user.Wake.Record(Caster.Center, move, direction, Power, Age == 0);
        WarlockParticles.Pool.Dash(Caster.Center, move, direction, Power, Age == 0);
        previous = Caster.Center;
        Lighting.AddLight(Caster.Center, .06f + .105f * Power, .17f + .03f * Power, .19f + .01f * Power);
    }

    public override bool PreDraw(ref Color lightColor) => false;
}

public sealed class DarkFlame : WarlockAttack
{
    private const int Radius = WarlockState.FlameRadius;
    protected override int Duration => WarlockState.FlameTime;
    private static readonly ulong[] litAt = new ulong[Main.maxNPCs];
    private FlameRing ring;
    private int lastOwnerTime = WarlockState.FlameTime + 1;
    private const int RemoteEndTimeout = 5 * 60;
    private int endWait;

    public override void SetDefaults()
    {
        base.SetDefaults();
        // Colliding supplies the large circular reach. The projectile itself has no sprite.
        Projectile.localNPCHitCooldown = WarlockState.FlameInterval - 1;
        Projectile.netImportant = true;
        Projectile.hide = true;
    }

    // Compare owner samples with each other. A peer's local clock can run ahead
    // when the caster drops frames, including while a new player is joining.
    public override void SendExtraAI(BinaryWriter writer) =>
        writer.Write((ushort)Math.Clamp(Projectile.timeLeft, 1, Duration));

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        int remaining = reader.ReadUInt16();
        if (Projectile.owner == Main.myPlayer || remaining <= 0 || remaining >= lastOwnerTime) return;
        lastOwnerTime = Projectile.timeLeft = remaining;
        endWait = 0;
    }

    public override void AI()
    {
        if (!Follow()) return;
        var user = Caster.GetModPlayer<WarlockPlayer>();
        if (Projectile.owner == Main.myPlayer) {
            if (!user.Burning) {
                Projectile.Kill();
                return;
            }
            // Terraria sends netUpdate after decrementing timeLeft.
            if (Main.netMode == NetmodeID.MultiplayerClient && Projectile.timeLeft > 1 &&
                (Age + 1) % (WarlockState.FlameInterval / 2) == 0)
                Projectile.netUpdate = true;
        }
        else if (Projectile.timeLeft == 1) {
            // Only the owner ends the effect. The fallback covers a missing kill
            // packet while still connected. Follow handles a disconnect immediately.
            if (++endWait <= RemoteEndTimeout) Projectile.timeLeft = 2;
        }
        if (WarlockState.Pulse(Age)) ResetHits();
        if (Main.dedServ) return;
        if (!user.Equipped) {
            ring?.Clear();
            return;
        }
        if (Age == 0) SoundEngine.PlaySound(SoundID.Item103 with { Pitch = -.45f, Volume = .5f }, Caster.Center);
        float strength = 1f - Caster.statLife / (float)Math.Max(1, Caster.statLifeMax2);
        Lighting.AddLight(Projectile.Center, .045f + .04f * strength, .007f, .08f + .065f * strength);

        // Emit on game ticks, even when only the far edge of a teammate's aura is visible.
        Vector2 half = Main.Camera.ScaledSize * .5f;
        Vector2 view = Main.Camera.ScaledPosition + half;
        Vector2 offset = view - Projectile.Center;
        if (!Caster.invis && user.Appearance > .6f && Math.Abs(offset.X) < half.X + 60 && Math.Abs(offset.Y) < half.Y + 80)
            FlameMotes.Burn(Caster, Age, strength);
        BurnVisibleEnemies(view, half);
        ring ??= new FlameRing();
        ring.Update(Projectile.Center, offset, half);
    }

    public override void OnKill(int timeLeft) => ring?.Clear();

    private void BurnVisibleEnemies(Vector2 view, Vector2 half)
    {
        const int budget = 24;
        Span<int> visible = stackalloc int[Main.maxNPCs];
        int count = 0;
        ulong tick = Main.GameUpdateCount + 1;
        foreach (var n in Main.ActiveNPCs) {
            if (n.hide || n.alpha >= 255 || n.type == NPCID.TargetDummy || litAt[n.whoAmI] == tick ||
                Math.Abs(n.Center.X - view.X) > half.X + n.width * .5f + 48 ||
                Math.Abs(n.Center.Y - view.Y) > half.Y + n.height * .5f + 70 ||
                !Touches(n.Hitbox, Projectile.Center, Radius) || !TryGetHitPool(Projectile, n, out _)) continue;
            litAt[n.whoAmI] = tick;
            if (n.alpha == 0 || Main.rand.NextFloat() < n.Opacity) visible[count++] = n.whoAmI;
        }
        if (count == 0) return;
        // Rotate through crowds, and only emit once for targets shared by several casters.
        int first = count > budget ? (int)(tick * budget % (ulong)count) : 0;
        int perTarget = Math.Max(1, budget / count);
        for (int i = 0; i < Math.Min(count, budget); i++) {
            var n = Main.npc[visible[(first + i) % count]];
            FlameMotes.Scorch(n.Center + new Vector2(0, n.gfxOffY), n.Size, n.velocity, perTarget);
        }
    }

    public override bool? CanDamage() => endWait == 0 && HasCaster && WarlockState.Pulse(Age) &&
        Caster.GetModPlayer<WarlockPlayer>().Equipped ? null : false;

    private int BurnAmount(NPC target, NPC root) =>
        WarlockState.PulseDamage(root.lifeMax, Age, BossBody(target, root));

    public override bool? CanHitNPC(NPC target)
    {
        if (base.CanHitNPC(target) == false || BurnAmount(target, Pool(target)) == 0)
            return false;
        return null;
    }
    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox) =>
        Touches(targetHitbox, Projectile.Center, Radius);

    public override void ModifyHitNPC(NPC target, ref NPC.HitModifiers modifiers)
    {
        if (!TryGetHitPool(Projectile, target, out var root)) return;
        int amount = BurnAmount(target, root);
        modifiers.DisableCrit();
        // Use a normal hit (including death, loot and networking), with fixed damage.
        modifiers.ModifyHitInfo += (ref NPC.HitInfo hit) => {
            hit.Damage = amount;
            hit.Crit = false;
            hit.Knockback = 0;
        };
    }
}
