using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using static Ironwake.Content.AttackTargets;

namespace Ironwake.Content;

public sealed class DragonflySpear : DragonflyAttack
{
    private enum Move { Jab, Wait, Miss, Cut, Fourth }
    private Move Mode { get => (Move)Projectile.ai[0]; set => Projectile.ai[0] = (float)value; }
    private int Age { get => (int)Projectile.ai[1]; set => Projectile.ai[1] = value; }
    private float Reach;
    private Vector2 Aim => Projectile.velocity.SafeNormalize(Vector2.UnitX);
    private bool Local => Projectile.owner == Main.myPlayer;
    private Vector2 origin, tip;
    private bool active, stopped, played;
    private readonly Dictionary<int, (NPC Enemy, NPC Root, int Type, int Tick)> marks = new();
    private const int Delay = 6;
    private const int ChargeTicks = 9;
    private static bool Ready(int t) => t >= ChargeTicks;
    private DragonflyLight light;
    private readonly HashSet<NPC> lightHits = new();
    private int waitSyncTicks, missingWeaponTicks;
    private Vector2 axis;
    private float extension;
    internal bool Dashing => Mode == Move.Cut && Age < DashTicks && !stopped;
    private float travelled;
    // Only real travel earns exit protection. A point-blank wall cannot farm frames.
    internal bool Current(Player p) => Projectile.active && Projectile.owner == p.whoAmI &&
        (uint)Projectile.whoAmI < Main.maxProjectiles &&
        Main.projectile[Projectile.whoAmI] == Projectile && Projectile.ModProjectile == this;
    internal bool Guarding => Mode == Move.Cut && travelled > 0f &&
        (Dashing || (travelled >= 32f && Age < stopAge + 4));
    private bool fourth => Mode == Move.Fourth;
    public override void ModifyHitNPC(NPC target, ref NPC.HitModifiers modifiers)
    {
        modifiers.SourceDamage *= Mode == Move.Cut ? 2f : fourth ? 1.5f : 1f;
        modifiers.HitDirectionOverride = Aim.X < 0 ? -1 : 1;
    }

    public override void SetStaticDefaults() => ProjectileID.Sets.HeldProjDoesNotUsePlayerGfxOffY[Type] = true;

    public override void SetDefaults()
    {
        Setup(12, 12);
        Projectile.ignoreWater = true;
        Projectile.tileCollide = false;
        Projectile.ownerHitCheck = true;
        Projectile.hide = true;
        Projectile.timeLeft = 90;
        Projectile.netImportant = true;
    }

    public override bool ShouldUpdatePosition() => false;
    public override bool? CanCutTiles() => false;
    public override bool? CanDamage() => active ? null : false;

    private bool Marked(NPC n) => marks.TryGetValue(n.whoAmI, out var m) &&
        m.Enemy == n && m.Type == n.type && m.Root == Pool(n) && m.Tick + Delay == Age;

    public override bool? CanHitNPC(NPC target) =>
        Mode == Move.Cut && !Marked(target) ? false : base.CanHitNPC(target);

    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox) =>
        active && (Mode == Move.Cut || OnBlade(targetHitbox));

    public override void SendExtraAI(BinaryWriter writer)
    {
        writer.Write(origin.X);
        writer.Write(origin.Y);
        writer.Write((byte)stopAge);
        writer.Write((byte)marks.Count);
        foreach (var pair in marks) {
            writer.Write((byte)pair.Key);
            writer.Write(pair.Value.Type);
            writer.Write((byte)pair.Value.Tick);
        }
    }

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        waitSyncTicks = 0;
        origin = new Vector2(reader.ReadSingle(), reader.ReadSingle());
        stopAge = reader.ReadByte();
        stopped = stopAge < DashTicks;
        marks.Clear();
        int count = reader.ReadByte();
        for (int i = 0; i < count; i++) {
            int id = reader.ReadByte(), type = reader.ReadInt32();
            int tick = reader.ReadByte();
            if (id < Main.maxNPCs) marks[id] = (Main.npc[id], Pool(Main.npc[id]), type, tick);
        }
    }

    public override void AI()
    {
        Player p = Main.player[Projectile.owner];
        // Inventory and projectile packets can arrive in either order. During
        // that grace period a stale weapon must not override the player's pose.
        bool equipped = p.HeldItem.type == ModContent.ItemType<RedDragonfly>();
        missingWeaponTicks = equipped ? 0 : missingWeaponTicks + 1;
        active = false;
        if (!p.active || p.dead || p.CCed || p.noItems || p.stoned || p.frozen ||
            (!equipped && (Local || missingWeaponTicks >= 12)) ||
            (!Local && Mode == Move.Wait && ++waitSyncTicks >= 180)) {
            Projectile.Kill();
            return;
        }
        if (!equipped) return;
        p.heldProj = Projectile.whoAmI;
        p.SetDummyItemTime(2);
        Projectile.timeLeft = 90;
        if (Mode == Move.Wait) {
            // Age saturates at 600. Use an independent clock for long holds.
            if (Local && ++waitSyncTicks >= 60) {
                waitSyncTicks = 0;
                Projectile.netUpdate = true;
            }
            if (Local && !Main.dedServ) {
                var dir = (Main.MouseWorld - p.MountedCenter).SafeNormalize(Aim);
                if (waitSyncTicks % 4 == 0 && Vector2.DistanceSquared(dir, lastAim) > .0025f) {
                    lastAim = dir;
                    Projectile.netUpdate = true;
                }
                Projectile.velocity = dir;
            }
            if (Local && !p.GetModPlayer<RamPlayer>().RightHeld) {
                if (Ready(Age)) BeginCut(p);
                else {
                    Mode = Move.Miss;
                    Projectile.ai[2] = 17;
                }
                Age = 0;
                Projectile.netUpdate = true;
            }
        }
        if (Math.Abs(Aim.X) > .001f) p.ChangeDir(Aim.X > 0 ? 1 : -1);
        axis = Aim;

        if (Mode == Move.Wait) {
            Age = Math.Min(Age + 1, 600);
            if (Age == ChargeTicks && !Main.dedServ)
                SoundEngine.PlaySound(SoundID.MenuTick with { Pitch = .44f, Volume = .36f }, p.Center);
            grip = Anchor(p);
            tip = grip + Aim * MathHelper.SmoothStep(69, 48, Math.Min(Age / 7f, 1f));
        } else if (Mode == Move.Cut) {
            Cut(p);
        } else {
            Jab(p);
        }
        if (!Projectile.active) return;
        Projectile.Center = tip;
        Pose(p);
        if (!Main.dedServ && edge > 0) {
            float f = edge / FullEdge;
            Lighting.AddLight(tip, new Vector3(.72f, .33f, .17f) * f);
            Lighting.AddLight(tip + axis * (edge * .46f), new Vector3(.48f, .20f, .11f) * f);
            Lighting.AddLight(tip + axis * (edge * .82f), new Vector3(.19f, .10f, .07f) * f);
        }
        if (Mode != Move.Wait && Local) {
            if (light == null || !light.Current(p.whoAmI)) {
                light = null;
                int id = Projectile.NewProjectile(Projectile.GetSource_FromThis(), tip, Vector2.Zero,
                    ModContent.ProjectileType<DragonflyLight>(), 1, 0, p.whoAmI, Mode == Move.Cut ? 1f : 0f);
                if ((uint)id < Main.maxProjectiles) {
                    light = Main.projectile[id].ModProjectile as DragonflyLight;
                    light?.Bind(lightHits);
                }
            }
            light?.Strike(grip, tip, axis, edge);
        }
    }

    // Keep drawing offsets out of combat geometry. PreDraw applies gfxOffY once.
    private static Vector2 Anchor(Player p) => p.RotatedRelativePoint(p.MountedCenter, true, false);

    private void Pose(Player p)
    {
        // Slide a fixed-length pole through two changing hand positions.
        float angle = axis.ToRotation() - p.fullRotation;
        p.itemRotation = (axis * p.direction).ToRotation();
        Projectile.rotation = axis.ToRotation();
        var stretch = extension < .22f ? Player.CompositeArmStretchAmount.Quarter :
            extension < .62f ? Player.CompositeArmStretchAmount.ThreeQuarters : Player.CompositeArmStretchAmount.Full;
        float elbow = p.direction * p.gravDir * (1f - extension);
        p.SetCompositeArmFront(true, stretch, angle - MathHelper.PiOver2 + .52f * elbow);
        p.SetCompositeArmBack(true, Player.CompositeArmStretchAmount.ThreeQuarters,
            angle - MathHelper.PiOver2 + .4f * elbow + .33f * p.direction);
    }

    private Vector2 lastAim;

    // A single extension fraction drives both the physical point and its edge.
    // As on vanilla spears, ownerHitCheck gates hits without shortening the thrust.
    private const float FullLength = DragonflyFx.PoleLength, FullEdge = DragonflyFx.MaxLight;
    private float edge;
    private Vector2 grip;
    private void Extend(Player p, float fraction, float rest)
    {
        grip = Anchor(p);
        extension = fraction;
        float length = MathHelper.Lerp(rest, FullLength, fraction);
        tip = grip + axis * length;
        edge = FullEdge * fraction;
        Reach = length + edge;
    }

    private bool OnBlade(Rectangle box)
    {
        const float radius = 6.5f;
        return MaceGeometry.Sweep(grip, tip - axis * radius, radius, box);
    }

    private void Jab(Player p)
    {
        int duration = Math.Clamp((int)Projectile.ai[2], 9, 60);
        if (Age == 0) {
            if (!Main.dedServ) SoundEngine.PlaySound(SoundID.Item1 with { Volume = .65f, Pitch = fourth ? -.32f : .12f }, p.Center);
            if (Mode != Move.Miss) Flock(p, fourth ? 1 : 0);
        }
        Age++;
        if (Age > duration) {
            Projectile.Kill();
            return;
        }
        int windup = Math.Max(1, duration / 8);
        int peak = Math.Max(windup + 2, (int)MathF.Round(duration * .45f));
        float rest = MathHelper.SmoothStep(69, 48, Math.Min(1, Age / (float)windup));
        float t = Age <= peak ? (Age - windup) / (float)(peak - windup) :
            (duration - Age) / (float)(duration - peak - 1);
        float thrust = MathHelper.SmoothStep(0, 1, Math.Clamp(t, 0, 1));
        // Ease back onto the aim line at both ends, even when auto-reusing.
        float dip = Age <= peak ? .050f * (1 - thrust) * Math.Min(1f, Age / (float)windup) :
            -.035f * MathF.Sin(MathHelper.Pi * thrust);
        axis = Aim.RotatedBy(p.direction * p.gravDir * dip);
        Extend(p, thrust, rest);
        active = Age > windup && Age <= peak + 3;
    }

    private void Flock(Player p, int variant)
    {
        if (!Local) return;
        Vector2 normal = new(-Aim.Y, Aim.X);
        int count = variant + 2;
        int damage = Math.Max(1, (int)MathF.Round(Projectile.damage *
            (RedDragonfly.SpiritDamage / (float)RedDragonfly.SpearDamage)));
        for (int i = -count; i <= count; i++) {
            // A staggered fan behind the wielder. Lift the lower wings off
            // the ground and pull the spawn inward if the back meets a wall.
            float lane = i / (float)count;
            float span = 32 + 7 * variant;
            float wing = lane * span - MathF.Sign(Aim.X) * (span - 6);
            Vector2 offset = -Aim * (42 + 15 * Math.Abs(i) + (i % 2 == 0 ? 12 : 0)) + normal * wing;
            if (Math.Abs(Aim.X) > .8f) offset.Y = Math.Clamp(offset.Y, -92, 11);
            Vector2 at = p.MountedCenter;
            for (int k = 1; k <= 24; k++) {
                var next = p.MountedCenter + offset * (k / 24f);
                if (WeaponTerrain.Blocked(next, 6)) break;
                at = next;
            }
            // The launch offset is also the initial velocity packet. Each
            // spirit unpacks it on its first AI tick before moving.
            Projectile.NewProjectile(Projectile.GetSource_FromThis(), at, at - p.MountedCenter,
                ModContent.ProjectileType<DragonflySpirit>(), damage, 1.5f, p.whoAmI, Aim.ToRotation(), lane, variant);
        }
    }

    private void BeginCut(Player p)
    {
        // Release movement attachments once when the charged thrust starts.
        if (p.mount.Active) p.mount.Dismount(p);
        if (p.grappling[0] >= 0) p.RemoveAllGrapplingHooks();
        p.pulley = false;
        Mode = Move.Cut;
        origin = p.MountedCenter;
        Flock(p, 2);
    }

    private readonly HashSet<NPC> seen = new();
    private void MarkBlade()
    {
        for (int i = 0; i < Main.maxNPCs; i++) {
            NPC n = Main.npc[i];
            if (n == null || !n.active || marks.ContainsKey(i) || !OnBlade(n.Hitbox) ||
                !TryGetHitPool(Projectile, n, out var root)) continue;
            // A wall prevents a new mark. Cover reached after contact cannot undo one.
            if (!n.noTileCollide && !Projectile.CanHitWithMeleeWeapon(n)) continue;
            if (!seen.Add(root)) continue;
            marks[i] = (n, root, n.type, Age);
            Projectile.netUpdate = true;
        }
    }

    private const int DashTicks = 24;
    private const float DashLength = 45 * 16f;
    private bool started;
    private int stopAge = DashTicks;
    private void Cut(Player p)
    {
        // The delayed hit belongs to the original contact. Marked and CanHitNPC
        // revalidate the target and its health pool when the cut lands.
        Projectile.ownerHitCheck = false;
        if (started) Age++;
        started = true;
        if (Age > stopAge + 12) {
            Projectile.Kill();
            return;
        }
        if (!played && !Main.dedServ) {
            DragonflyFx.CutSound(origin);
            played = true;
        }
        if (Local && Dashing) p.GetModPlayer<DragonflyGuard>().Queue(this);

        float extend = MathHelper.SmoothStep(0, 1, Math.Clamp((Age + 1) / 5f, 0, 1));
        float retract = MathHelper.SmoothStep(0, 1, Math.Clamp((Age - stopAge) / 10f, 0, 1));
        Extend(p, extend * (1 - retract), 46);
        if (Local && Age <= stopAge) MarkBlade();
        foreach (var mark in marks.Values) {
            if (Age == mark.Tick + Delay) {
                active = true;
                break;
            }
        }
    }

    private static float AtTick(int tick)
    {
        float t = tick / (float)DashTicks;
        return DashLength * (t - .5f * MathF.Sin(t * MathHelper.TwoPi) / MathHelper.TwoPi);
    }

    // Move the player by this tick's share of the dash. A projectile knockback,
    // moving target or missed simulation tick must never count as a wall.
    internal void Advance(Player p)
    {
        if (!Dashing || !Local || !Current(p) ||
            p.dead || !p.active || p.CCed || p.noItems || p.stoned || p.frozen ||
            p.HeldItem.type != ModContent.ItemType<RedDragonfly>()) return;

        Vector2 travel = Aim * (AtTick(Age + 1) - AtTick(Age));
        float fraction = WeaponTerrain.ClearFraction(p.position, travel, p.width, p.height);
        if (fraction < 1f) {
            stopAge = Age + 1;
            stopped = true;
            Projectile.netUpdate = true;
        }
        // Commit once. Normal movement would otherwise apply liquid drag or
        // snag a one-way platform and shorten a clear 45-tile dash.
        // Sum only our own displacement, using the same rounded positions as tile collision.
        // The requested steps can add up to just under 32 at an exact two-tile stop.
        Vector2 before = p.position;
        p.position += travel * fraction;
        travelled += Vector2.Distance(before, p.position);
        p.velocity = Vector2.Zero;
        p.fallStart = (int)(p.position.Y / 16);
        if (Main.netMode == NetmodeID.MultiplayerClient && (stopped || Age % 4 == 3))
            NetMessage.SendData(MessageID.PlayerControls, -1, -1, null, p.whoAmI);
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if (missingWeaponTicks > 0) return false;
        Vector2 offset = new(0, Main.player[Projectile.owner].gfxOffY);
        Vector2 point = tip + offset;
        if (Mode == Move.Cut) {
            DragonflyFx.Release(grip + offset, grip + offset + Aim * Math.Min(Reach, 156), Aim, Age);
            foreach (var pair in marks) {
                NPC n = pair.Value.Enemy;
                if (n != null && n.whoAmI == pair.Key && n.type == pair.Value.Type && Main.npc[pair.Key] == n &&
                    TryGetHitPool(Projectile, n, out var root) && root == pair.Value.Root)
                    DragonflyFx.Wound(n, Aim, Age - pair.Value.Tick - Delay);
            }
        }
        DragonflyFx.Spear(Type, point, axis, lightColor, fourth, edge);
        if (Mode == Move.Wait) DragonflyFx.Land(point, Aim, Age, Ready(Age));
        return false;
    }
}

public sealed class DragonflyGuard : ModPlayer
{
    private int jabs, timeout;
    private DragonflySpear queued, moving;
    internal void Queue(DragonflySpear spear) => moving = queued = spear;

    private bool Protected => moving != null && moving.Guarding && moving.Current(Player) &&
        Player.active && !Player.dead && !Player.CCed && !Player.noItems && !Player.stoned && !Player.frozen &&
        Player.HeldItem.type == ModContent.ItemType<RedDragonfly>();

    public override void PreUpdateMovement()
    {
        var current = queued;
        queued = null;
        current?.Advance(Player);
    }

    internal int NextAttack(bool right)
    {
        if (right) {
            timeout = jabs = 0;
            return 1;
        }
        timeout = 50;
        jabs = (jabs + 1) % 4;
        return jabs == 0 ? 4 : 0;
    }

    public override void PostUpdate()
    {
        if (moving != null && !Protected) moving = null;
        if (timeout > 0 && (--timeout == 0 || Player.dead || Player.HeldItem.type != ModContent.ItemType<RedDragonfly>()))
            timeout = jabs = 0;
    }

    public override void UpdateDead()
    {
        timeout = jabs = 0;
        queued = moving = null;
    }

    public override bool CanBeHitByNPC(NPC npc, ref int cooldownSlot) => !Protected;

    // Keep vanilla immunity timers untouched and respect unavoidable attacks.
    public override bool ImmuneTo(PlayerDeathReason damageSource, int cooldownCounter, bool dodgeable) =>
        dodgeable && Protected;
}
