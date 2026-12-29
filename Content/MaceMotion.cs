using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using static Ironwake.Content.RamRules;
using static Ironwake.Content.AttackTargets;

namespace Ironwake.Content;

// One projectile for the entire move. Its centre always tracks the damaging part of the mace.
// The handle and afterimages never participate in hit detection.
public sealed partial class MaceMotion : ModProjectile
{
    public override string Texture => "Ironwake/Content/Head";
    private Player Owner => Main.player[Projectile.owner];
    private Move Mode { get => (Move)(int)Projectile.ai[0]; set => Projectile.ai[0] = (float)value; }
    private ref float Age => ref Projectile.ai[1];
    private float Duration => Math.Clamp(Projectile.ai[2], 14, 120);
    private Vector2 Aim => Projectile.velocity.SafeNormalize(Vector2.UnitX);
    private int Facing => Aim.X < 0 ? -1 : 1;
    private bool Plunge => Slam(Mode);
    private bool Hot => !Braced && Charged(Mode);
    private float HitRadius => (Hot && !Plunge ? ChargedRadius : HeadRadius) * Projectile.scale;
    private Vector2 hand, socket, previous, epicenter, contact;
    private float handleAngle, contactAngle;
    private bool hitting, swung, previousActive, stopped;
    private SolidFace contactFace;
    private float BlastRadius => Mode == Move.Sunder ? SunderRadius : Plunge ? SlamRadius : Hot ? PulseRadius : LightRadius;
    private bool Local => Projectile.owner == Main.myPlayer;
    private int missingWeaponTicks;
    internal bool Current(Player player) => Projectile.active && Projectile.owner == player.whoAmI &&
        (uint)Projectile.whoAmI < Main.maxProjectiles && Main.projectile[Projectile.whoAmI] == Projectile &&
        Projectile.ModProjectile == this;
    private FaultLine fault;
    private bool Fracture => fault != null && ringAge > 0;
    private readonly HashSet<NPC> paid = new();
    private NPC pendingRoot;
    private int pendingBonus;
    private bool showSplit;
    private int ringAge = 100;
    private readonly Vector2[] trail = new Vector2[6];
    private int trailCount;

    public override void SetStaticDefaults()
    {
        ProjectileID.Sets.HeldProjDoesNotUsePlayerGfxOffY[Type] = true;
        ProjectileID.Sets.AllowsContactDamageFromJellyfish[Type] = true;
    }

    public override void SetDefaults()
    {
        Projectile.width = Projectile.height = 44;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.Melee;
        Projectile.timeLeft = 600;
        Projectile.netImportant = true;
        Projectile.penetrate = -1;
        Projectile.tileCollide = false;
        Projectile.ignoreWater = true;
        Projectile.ownerHitCheck = true;
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = -1;
        Projectile.hide = true;
    }

    public override bool ShouldUpdatePosition() => false;
    public override bool? CanCutTiles() => false;
    public override bool? CanDamage() => hitting || RushWaveActive ? null : false;

    public override void SendExtraAI(BinaryWriter writer)
    {
        writer.Write(stopped);
        writer.Write(fallSpeed);
        writer.WriteVector2(epicenter);
        writer.WriteVector2(contact);
        writer.Write(contactAngle);
        writer.Write((byte)Math.Min(ringAge, 100));
        writer.Write((byte)contactFace);
        WriteRush(writer);
    }

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        bool fresh = !stopped;
        stopped = reader.ReadBoolean();
        float syncedSpeed = reader.ReadSingle();
        fallSpeed = float.IsFinite(syncedSpeed) ? Math.Max(LaunchSpeed, syncedSpeed) : LaunchSpeed;
        epicenter = reader.ReadVector2();
        contact = reader.ReadVector2();
        contactAngle = reader.ReadSingle();
        ringAge = reader.ReadByte();
        contactFace = (SolidFace)reader.ReadByte();
        ReadRush(reader);
        Projectile.ownerHitCheck = !stopped;
        if (Mode == Move.Sunder && stopped && contactFace == SolidFace.Floor)
            fault = FaultLine.Create(epicenter);
        if (fresh && stopped) ImpactEffects();
    }

    public override void AI()
    {
        Player p = Owner;
        bool equipped = p.HeldItem.type == ModContent.ItemType<IronwakeMace>();
        missingWeaponTicks = equipped ? 0 : missingWeaponTicks + 1;
        if (!p.active || p.dead || p.CCed || p.noItems || p.stoned || p.frozen ||
            (!equipped && (Local || missingWeaponTicks >= 12)) ||
            (Local && Plunge && !stopped && !RamPlayer.CanSlam(p))) {
            Projectile.Kill();
            return;
        }
        if (!equipped) {
            hitting = false;
            trailCount = 0;
            return;
        }
        bool bracing = !stopped && !Plunge && !Rushing && Brace(p);
        if (!Projectile.active) return;
        p.ChangeDir(Facing);
        p.heldProj = Projectile.whoAmI;
        p.SetDummyItemTime(2);
        Projectile.scale = 1.34f * Math.Clamp(p.GetAdjustedItemScale(p.HeldItem), .7f, 1.65f);
        previous = Projectile.Center;
        previousActive = hitting;
        hitting = false;

        if (stopped) {
            ringAge++;
            float recovery = Smooth((ringAge - 3) / 11f);
            Pose(contactAngle - (Plunge ? .89f : .48f) * recovery);
            float follow = Math.Max(recovery, Smooth((Vector2.Distance(contact, hand) - 81f) / 65f));
            Projectile.Center = Vector2.Lerp(contact, socket, follow);
            Projectile.rotation = (Projectile.Center - hand).ToRotation() + MathHelper.PiOver4;
            hitting = ringAge <= PulseTicks || fault != null && ringAge < (FaultSteps + 1) * StepTicks;
            if (ringAge >= (fault == null ? RecoveryTicks : FaultLine.Lifetime)) {
                Projectile.Kill();
                return;
            }
        } else if (Rushing) {
            Rush(p);
        } else if (Plunge) {
            Drop(p);
        } else if (bracing) {
            // Share the original windup so a tap costs no extra frames.
            Age = Math.Min(Age + 1, Duration * Windup - .25f);
            Pose(Offset(Age / Duration));
            Projectile.Center = socket;
            Projectile.rotation = handleAngle + MathHelper.PiOver4;
        } else {
            float phase = ++Age / Duration;
            float angle = Offset(phase);
            Pose(angle);
            Projectile.Center = socket;
            Projectile.rotation = handleAngle + MathHelper.PiOver4;
            hitting = Active(phase);
            if (hitting) StrikeTerrain(previous, socket, angle);
            if (phase >= Windup) Whoosh();
            if (phase >= 1f) Projectile.Kill();
        }

        if (!Projectile.active) return;
        // Also constrain the non-damaging windup and recovery; otherwise the
        // interpolation back to the socket can put the art inside a slope.
        if (stopped || !hitting) {
            SolidFace face = contactFace;
            if (TraceTile(p.MountedCenter, Projectile.Center, out Vector2 corrected)) {
                Projectile.Center = corrected;
                Projectile.rotation = (corrected - hand).ToRotation() + MathHelper.PiOver4;
            }
            contactFace = face;
        }
        if (!previousActive || (!(Plunge && sweptFall && (!stopped || ringAge == 0)) &&
            !MaceGeometry.Continuous(previous, Projectile.Center))) {
            previous = Projectile.Center;
            trailCount = 0;
        }
        if (Main.dedServ) return;
        if (Hot) Lighting.AddLight(Projectile.Center, .21f, .07f, .32f);
        if (hitting && !stopped) {
            for (int i = trail.Length - 1; i > 0; i--) trail[i] = trail[i - 1];
            trail[0] = Projectile.Center;
            trailCount = Math.Min(trail.Length, trailCount + 1);
        } else trailCount = 0;
    }

    private void Whoosh()
    {
        if (swung || Main.dedServ) return;
        swung = true;
        SoundEngine.PlaySound(SoundID.Item1 with { Pitch = Hot ? -.65f : -.35f, Volume = .8f }, hand);
    }

    // The player moves through Terraria's normal movement step. Never teleport
    // to the next floor or mistake the extended hammer for the player's feet.
    private float fallSpeed = LaunchSpeed;
    private float expectedTravel;
    private Vector2 lastFoot, headLanding;
    private bool headFirst, sweptFall;
    private int fallGravity, stalledTicks;

    internal void Drive(Player p)
    {
        if (Rushing) {
            DriveRush(p);
            return;
        }
        if (!Local || stopped || !Plunge || !Current(p) || p != Owner ||
            !p.active || !RamPlayer.CanSlam(p) || p.HeldItem.type != ModContent.ItemType<IronwakeMace>()) return;
        int g = (int)p.gravDir;
        if (g != fallGravity) return;
        p.jump = 0;
        p.fallStart = (int)(p.position.Y / 16);
        Vector2 foot = g < 0 ? p.Top : p.Bottom;
        // Constant acceleration, no terminal velocity. Resolve the nearest
        // surface before handing a single safe displacement to the player.
        float step = fallSpeed + Acceleration * .5f;
        Vector2 down = Vector2.UnitY * g;
        if (WeaponTerrain.Cross(foot, foot + down * step, p.width * .5f, g, out var support))
            step = Math.Max(0, (support.Y - foot.Y) * g);
        headFirst = false;
        if (Age >= 6 && step > 0) {
            Vector2 edge = Projectile.Center + down * DropHalf;
            if (WeaponTerrain.Cross(edge, edge + down * step, CoreHalf, g, out headLanding) &&
                (headLanding.Y - foot.Y) * g < step - .01f) {
                headFirst = true;
                step = Math.Max(0, (headLanding.Y - edge.Y) * g);
            }
        }
        expectedTravel = step;
        p.velocity = down * step;
    }

    private int DropHalf => Math.Max(18, CoreHalf);

    private void Drop(Player p)
    {
        Age++;
        int g = (int)p.gravDir;
        Vector2 down = Vector2.UnitY * g;
        Vector2 bottom = g < 0 ? p.Top : p.Bottom;
        if (Age == 1) {
            fallGravity = g;
            lastFoot = bottom;
            if (Local) fallSpeed = Math.Max(LaunchSpeed, p.velocity.Y * g);
        }
        if (Local && fallGravity != g) {
            Projectile.Kill();
            return;
        }

        float descent = (bottom.Y - lastFoot.Y) * g;
        sweptFall = Local && Age > 1 && Math.Abs(bottom.X - lastFoot.X) <= 4f &&
            descent >= 0 && descent <= expectedTravel + 2f;
        bool landing = false;
        Vector2 foot = bottom;
        if (sweptFall && WeaponTerrain.Cross(lastFoot, bottom, p.width * .5f, g, out var surface)) {
            p.position.Y += surface.Y - bottom.Y;
            bottom = g < 0 ? p.Top : p.Bottom;
            descent = (bottom.Y - lastFoot.Y) * g;
            foot = surface;
            landing = true;
        }
        if (sweptFall && descent > 0) {
            // Use the actual travelled fraction on the contact tick. The engine
            // may already have zeroed velocity, including on sloped tiles.
            fallSpeed = MathF.Sqrt(fallSpeed * fallSpeed + 2f * Acceleration * descent);
        }
        if (Local && Age > 1 && !sweptFall) fallSpeed = LaunchSpeed;
        bool grounded = WeaponTerrain.Cross(bottom, bottom + down * .1f, p.width * .5f, g, out var floor);
        if (!landing && grounded) foot = floor;
        if (!landing && sweptFall && headFirst && descent >= expectedTravel - .05f) {
            foot = headLanding;
            landing = true;
        }
        headFirst = false;
        lastFoot = bottom;
        float swing = landing ? 1f : Smooth(Age / 6f);
        float angle = MathHelper.Lerp(-1.48f, .33f, swing);
        Pose(angle);
        Vector2 baseOffset = down * DropHalf;
        Vector2 low = bottom + Vector2.UnitX * (49 * Facing) - baseOffset;
        Vector2 target = Vector2.Lerp(socket, low, swing);
        TraceTile(p.MountedCenter, target, out Vector2 clearHead);
        if (Local && !landing && sweptFall &&
            WeaponTerrain.Cross(previous + baseOffset, clearHead + baseOffset, CoreHalf, g, out var hit) &&
            (!grounded || (hit.Y - foot.Y) * g < -.01f)) {
            foot = hit;
            landing = true;
        }
        if (landing && Math.Abs(foot.X - bottom.X) > p.width * .5f)
            TraceTile(p.MountedCenter, foot - baseOffset, out clearHead);
        Projectile.Center = clearHead;
        Projectile.rotation = (Projectile.Center - hand).ToRotation() + MathHelper.PiOver4;
        contactFace = SolidFace.None;
        hitting = Age >= 4;
        if (Age >= 3) Whoosh();
        if (!Local) return;
        if (landing || (grounded && Age >= 6)) {
            p.fallStart = (int)(p.position.Y / 16);
            p.velocity.Y = 0;
            contactFace = g < 0 ? SolidFace.Ceiling : SolidFace.Floor;
            Impact(foot, angle);
        } else {
            // If a custom collision hook halts movement on an unknown surface,
            // release the swing instead of forcing the player down indefinitely.
            // Never manufacture an impact or damage in empty space.
            bool blocked = !grounded && Age > 1 && expectedTravel > .1f &&
                Math.Abs(descent) < .01f && Math.Abs(p.velocity.Y) < .01f;
            stalledTicks = blocked ? stalledTicks + 1 : 0;
            if (stalledTicks >= 6) {
                Projectile.Kill();
                return;
            }
            p.GetModPlayer<RamPlayer>().Queue(this);
        }
    }

    private void Pose(float offset)
    {
        Player p = Owner;
        handleAngle = Aim.ToRotation() + offset * Facing * p.gravDir;
        float arm = handleAngle - MathHelper.PiOver2;
        p.SetCompositeArmFront(true, Player.CompositeArmStretchAmount.Full, arm);
        hand = p.GetFrontHandPosition(Player.CompositeArmStretchAmount.Full, arm);
        if (p.gravDir < 0f)
            hand.Y = p.Bottom.Y + (p.position.Y - hand.Y);
        hand.Y += p.gfxOffY;
        socket = hand + handleAngle.ToRotationVector2() * (GripToCore * Projectile.scale);
    }

    // Swings and rushes share the same core, spikes, one-way surfaces and impact effects.
    // The enlarged charged aura only affects NPCs.
    private bool StrikeTerrain(Vector2 from, Vector2 to, float angle)
    {
        Player p = Owner;
        // Rush starts are measured from the player, even for a reach over 96 px.
        bool sweep = Rushing || MaceGeometry.Continuous(from, to);
        bool traceHead = sweep && from != p.MountedCenter;
        bool falling = sweep && (to.Y - from.Y) * p.gravDir > 0;
        Vector2 limit = to, surface = default;
        bool landed = falling && p.gravDir > 0 &&
            WeaponTerrain.SwingSurface(from, to, HeadRadius * Projectile.scale, out surface, out limit);
        if ((falling && traceHead && TraceTile(from, limit, out Vector2 safe)) ||
            TraceTile(p.MountedCenter, limit, out safe) ||
            (!falling && traceHead && TraceTile(from, limit, out safe))) {
            Projectile.Center = safe;
            Impact(safe, angle);
        } else if (landed) {
            Projectile.Center = limit;
            contactFace = SolidFace.Floor;
            Impact(surface, angle);
        }
        return stopped;
    }

    private int CoreHalf => Math.Clamp((int)MathF.Round(11f * Projectile.scale), 10, 19);

    // Solid blocks occlude the whole swing. One-way surfaces are tested
    // separately against the descending core only.
    private bool TraceTile(Vector2 from, Vector2 to, out Vector2 safe)
    {
        safe = from;
        int half = CoreHalf;
        // In a narrow passage the full head may not fit at the hand. Prefer
        // a nearby clear pose on the player's side of the obstruction.
        if (WeaponTerrain.Blocked(from, half)) {
            for (int d = 1; d <= half * 2; d++) {
                Vector2 nudge = Vector2.UnitY * (Owner.gravDir * d);
                Vector2 side = Vector2.UnitX * (Facing * d);
                if (!WeaponTerrain.Blocked(from - nudge, half)) { safe = from - nudge; break; }
                if (!WeaponTerrain.Blocked(from - side, half)) { safe = from - side; break; }
                if (!WeaponTerrain.Blocked(from + side, half)) { safe = from + side; break; }
                if (!WeaponTerrain.Blocked(from + nudge, half)) { safe = from + nudge; break; }
            }
            from = safe;
        }
        int steps = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(from, to) / 3f));
        for (int j = 1; j <= steps; j++) {
            Vector2 at = Vector2.Lerp(from, to, j / (float)steps);
            if (WeaponTerrain.Blocked(at, half)) {
                Vector2 motion = at - safe;
                bool blockX = WeaponTerrain.Blocked(new Vector2(at.X, safe.Y), half);
                bool blockY = WeaponTerrain.Blocked(new Vector2(safe.X, at.Y), half);
                contactFace = BlastFrames.Resolve(motion.X, motion.Y, blockX, blockY);
                for (int k = 0; k < 8; k++) {
                    Vector2 mid = (safe + at) * .5f;
                    if (WeaponTerrain.Blocked(mid, half)) at = mid;
                    else safe = mid;
                }
                return true;
            }
            safe = at;
        }
        return false;
    }

    // A horizontal CanHitLine also tests adjacent tiles. A floor next to the
    // blast must not shield targets standing on that same floor.
    private static bool ClearBlastPath(Vector2 from, Rectangle target)
    {
        Vector2 to = target.Center.ToVector2();
        return WeaponTerrain.ClearFraction(from - Vector2.One, to - from, 2, 2) >= 1f;
    }

    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
    {
        if (Rushing) {
            if (RushContact(targetHitbox) || RushWaveHits(targetHitbox, out _)) return true;
            if (!stopped) return false;
        }
        if (!hitting) return false;
        if (!stopped)
            return MaceGeometry.Sweep(previous, Projectile.Center, HitRadius, targetHitbox);

        // The center pulse and travelling fissure share one hit ledger.
        // A target outside the advancing columns can still be inside the ring.
        if (Fracture && fault.Touches(ringAge, targetHitbox)) return true;
        if (ringAge > PulseTicks) return false;
        bool inverted = contactFace == SolidFace.Ceiling;
        if (Plunge && (inverted ? targetHitbox.Bottom <= epicenter.Y : targetHitbox.Top >= epicenter.Y))
            return false;
        Vector2 origin = Plunge ? epicenter + Vector2.UnitY * (inverted ? 3 : -3) : epicenter;
        bool direct = !Rushing && ringAge == 0 && MaceGeometry.Sweep(previous, contact, HitRadius, targetHitbox);
        return (direct || MaceGeometry.Disc(epicenter, Front(ringAge, BlastRadius), targetHitbox)) &&
            ClearBlastPath(origin, targetHitbox);
    }

    // Some vanilla boss parts have independent health and no realLife link.
    private static bool BossPart(int type) => type is NPCID.SkeletronHand or NPCID.WallofFleshEye or
        NPCID.PrimeCannon or NPCID.PrimeLaser or NPCID.PrimeSaw or NPCID.PrimeVice or
        NPCID.GolemFistLeft or NPCID.GolemFistRight or NPCID.GolemHead or NPCID.GolemHeadFree or
        NPCID.MoonLordHand or NPCID.MoonLordHead or NPCID.MoonLordCore or
        NPCID.TheDestroyerBody or NPCID.TheDestroyerTail;

    public override bool? CanHitNPC(NPC target)
    {
        return TryGetHitPool(Projectile, target, out var root) && !paid.Contains(root) ? null : false;
    }

    public override void ModifyHitNPC(NPC target, ref NPC.HitModifiers modifiers)
    {
        float speedFactor = Plunge ? fallSpeed / LaunchSpeed : 1f;
        modifiers.SourceDamage *= Fracture ? FaultDamage : Multiplier(Mode) * speedFactor;
        Vector2 origin = stopped ? epicenter : Owner.Center;
        directRushHit = Rushing && RushContact(target.Hitbox);
        if (Rushing && !directRushHit) RushWaveHits(target.Hitbox, out origin);
        if (directRushHit) modifiers.Knockback *= 0f; // One directional impulse after the hit.
        else modifiers.Knockback *= Plunge && stopped ? 2f : Hot ? 1.5f : 1f;
        float direction = target.Center.X - origin.X;
        modifiers.HitDirectionOverride = Math.Abs(direction) < 1f ? Facing : Math.Sign(direction);

        pendingRoot = null;
        showSplit = false;
        if (!TryGetHitPool(Projectile, target, out var pool) || paid.Contains(pool)) return;
        pendingRoot = pool;
        // Divide life directly to avoid overflow, premature rounding and
        // applying a minimum of ten points to a low-health target.
        bool boss = IsBoss(target, pool) || BossPart(target.type) || BossPart(pool.type);
        int divisor = boss ? (Hot ? 20 : 50) : (Hot ? 2 : 5);
        int bonus = Math.Max(1, pool.lifeMax / divisor);
        // Added after armor and crit, but before final reduction and the damage cap.
        // The hit callback is cosmetic only. Never raise the engine's resolved damage.
        var ordinary = modifiers;
        modifiers.FinalDamage.Base += bonus;
        var boosted = modifiers;
        modifiers.ModifyHitInfo += (ref NPC.HitInfo info) => {
            if (info.InstantKill || info.HideCombatText) return;
            int damage = Projectile.damage > 0 ? Projectile.damage : BaseDamage;
            int extra = boosted.GetDamage(damage, info.Crit) - ordinary.GetDamage(damage, info.Crit);
            pendingBonus = Math.Min(extra, info.Damage - 1);
            if (pendingBonus <= 0) return;
            showSplit = true;
            info.HideCombatText = true;
        };
    }

    public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
    {
        if (pendingRoot != null) {
            if (damageDone > 0 && paid.Add(pendingRoot) && directRushHit) {
                // Trigger even on a lethal hit, before checking if the target can be launched.
                // A terrain impact on this tick already created the shared blast.
                if (!stopped) StartRushWave(target.Center);
                LaunchEnemy(target, pendingRoot);
            }
            pendingRoot = null;
            if (!Main.dedServ && showSplit && damageDone > 0) {
                int normal = hit.Damage - pendingBonus;
                if (normal > 0)
                    CombatText.NewText(target.Hitbox, hit.Crit ? CombatText.DamagedHostileCrit :
                        CombatText.DamagedHostile, normal, hit.Crit);
                var above = new Rectangle((int)target.Center.X - 8, target.Top.ToPoint().Y - 32, 16, 12);
                CombatText.NewText(above, new Color(193, 104, 255), pendingBonus);
            }
        }
        if (stopped || Rushing) return;
        if (Mode == Move.Crush) {
            Impact(Projectile.Center, Offset(Age / Duration));
            return;
        }
        // Body contact must not cancel a plunge or the ground-seeking Sunder.
        if (!Main.dedServ) MaceFx.Burst(Projectile.Center, 6, 2.8f);
    }

    private void Impact(Vector2 at, float angle)
    {
        if (stopped) return;
        stopped = hitting = true;
        Projectile.ownerHitCheck = false;
        contact = Projectile.Center;
        contactAngle = angle;
        epicenter = at;
        ringAge = 0;
        if (Mode == Move.Sunder && contactFace == SolidFace.Floor) fault = FaultLine.Create(epicenter);
        ImpactEffects();
        if (Local) Projectile.netUpdate = true;
    }

    private void ImpactEffects()
    {
        if (Main.dedServ) return;
        if (ringAge <= 3) MaceFx.Burst(epicenter, Hot ? 14 : 8, Hot ? 5f : 3f);
        // The pressure front is drawn independently of the short debris plume.
        // Only the aerial detonation on a charged enemy uses the full blast atlas.
        float plume = contactFace == SolidFace.None ? BlastRadius : BlastRadius * .53f;
        BlastSystem.Emit(epicenter, contactFace, plume, ringAge);
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if (missingWeaponTicks > 0) return false;
        var head = TextureAssets.Projectile[Type].Value;
        var assets = ModContent.GetInstance<BlastSystem>();
        bool hot = Hot;
        Color steel = Color.Lerp(lightColor, Color.White, hot ? 0.40f : 0.17f);
        MaceFx.Streak(trail, trailCount, hot);
        if (Braced) MaceFx.BraceRing(Projectile.Center, holdTicks / (float)BraceTicks);
        if (stopped) {
            int half = Plunge ? (contactFace == SolidFace.Ceiling ? -1 : 1) : 0;
            MaceFx.Shock(epicenter, Front(ringAge, BlastRadius), ringAge, half, hot);
        }
        if (hot && !Plunge && (!stopped || ringAge < 5))
            MaceFx.Mantle(Projectile.Center, HitRadius, handleAngle, stopped ? 1f - ringAge * .2f : 1f);
        fault?.Draw(ringAge);
        // Shorten the visible shaft on a point-blank hit so it cannot stick
        // through the head. Restore its nominal length as the arm recoils.
        float shaftAngle = stopped || Plunge || Rushing ? (Projectile.Center - hand).ToRotation() : handleAngle;
        float shaftScale = stopped || Plunge || Rushing ? Math.Clamp(Vector2.Distance(hand, Projectile.Center) / GripToCore,
            Projectile.scale * 0.22f, Projectile.scale) : Projectile.scale;
        if (assets.Haft.IsLoaded)
            Main.EntitySpriteDraw(assets.Haft.Value, hand - Main.screenPosition, null, steel, shaftAngle + MathHelper.PiOver4,
                new Vector2(13, 61), shaftScale, SpriteEffects.None);
        Main.EntitySpriteDraw(head, Projectile.Center - Main.screenPosition, null, steel, Projectile.rotation,
            head.Size() * 0.5f, Projectile.scale * HeadScale, SpriteEffects.None);
        if (assets.Latch.IsLoaded)
            Main.EntitySpriteDraw(assets.Latch.Value, Projectile.Center - Main.screenPosition, null, hot ? Color.White : Color.White * 0.28f,
                Projectile.rotation, head.Size() * 0.5f, Projectile.scale * HeadScale, SpriteEffects.None);
        return false;
    }
}
