using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using static Ironwake.Content.RamRules;
using static Ironwake.Content.AttackTargets;

namespace Ironwake.Content;

public sealed partial class MaceMotion
{
    private int holdTicks, syncClock;
    private bool committed, rushStarted, bodyBlocked;
    private int lastStep = RushTicks;
    private Vector2 rushFrom, sentAim;
    private bool Rushing => Mode is Move.Ram or Move.LegacyRam;
    private bool Braced => !committed && holdTicks > 0 && !Plunge && !Rushing;

    private bool Brace(Player p)
    {
        if (committed) return false;
        if (!Local && ++syncClock >= 180) {
            Projectile.Kill();
            return false;
        }
        Projectile.timeLeft = 600;
        if (Local) {
            var rider = p.GetModPlayer<RamPlayer>();
            Vector2 cursor = (Main.MouseWorld - p.MountedCenter).SafeNormalize(Aim);
            // Keep the ground-seeking aim only while a short release can still split the floor.
            if (holdTicks >= 3 && (Mode != Move.Sunder || holdTicks >= BraceTicks - 1))
                Projectile.velocity = cursor;
            if (!rider.LeftHeld) {
                committed = true;
                Projectile.netUpdate = true;
                if (holdTicks >= BraceTicks) {
                    if (p.mount.Active) p.mount.Dismount(p);
                    if (p.grappling[0] >= 0) p.RemoveAllGrapplingHooks();
                    p.pulley = false;
                    Projectile.velocity = cursor;
                    Mode = Move.Ram;
                    Age = 0;
                    // Preserve the meter and exclude the forced displacement from run distance.
                    rider.MeterPausedBy = this;
                } else if (Charged(Mode)) {
                    rider.Meter.Clear();
                    rider.MeterPausedBy = this;
                }
                return false;
            }
            if (++syncClock >= 60 || (syncClock >= 5 && Vector2.DistanceSquared(Aim, sentAim) > .005f)) {
                syncClock = 0;
                sentAim = Aim;
                Projectile.netUpdate = true;
            }
        }
        if (holdTicks < BraceTicks && ++holdTicks == BraceTicks && !Main.dedServ) {
            SoundEngine.PlaySound(SoundID.MaxMana with { Pitch = .28f, Volume = .55f }, Projectile.Center);
            MaceFx.Burst(Projectile.Center, 12, 3f);
        }
        if (!Main.dedServ && holdTicks >= 5) {
            float t = holdTicks / (float)BraceTicks;
            Lighting.AddLight(Projectile.Center, .24f * t, .09f * t, .36f * t);
            if (holdTicks < BraceTicks) {
                Vector2 offset = (holdTicks * 2.4f).ToRotationVector2();
                MaceFx.Spark(Projectile.Center + offset * 28f, -offset * 3f, true, .95f);
            }
        }
        return true;
    }

    private void Rush(Player p)
    {
        if (Local && !RamPlayer.CanSlam(p)) {
            Projectile.Kill();
            return;
        }
        if (rushStarted) Age++;
        else {
            rushStarted = true;
            Whoosh();
            if (!Main.dedServ) MaceFx.Burst(p.MountedCenter, 12, 3.8f);
        }
        if (Age >= lastStep + RushRecovery && !RushWaveActive) {
            Projectile.Kill();
            return;
        }
        float recovery = Smooth((Age - lastStep) / RushRecovery);
        Pose(-.55f * recovery);
        Vector2 at = p.MountedCenter;
        if (!Local || Age == 0 || !MaceGeometry.Continuous(rushFrom, at)) rushFrom = at;
        Vector2 extension = Vector2.Lerp(at + Aim * (GripToCore * Projectile.scale), socket, recovery);
        hitting = Age <= lastStep;
        if (Local && hitting) {
            // Start at the player, never sweep from the raised windup pose.
            Vector2 from = Age == 0 || !MaceGeometry.Continuous(previous, extension) ? at : previous;
            Projectile.Center = extension;
            if (!StrikeTerrain(from, extension, 0f) && bodyBlocked) {
                // A corner can catch the player's shoulder while the hammer clears it.
                Projectile.Center = at;
                Impact(at, 0f);
            }
        } else {
            TraceTile(at, extension, out var safe);
            Projectile.Center = safe;
        }
        Vector2 head = Projectile.Center;
        Projectile.rotation = (head - hand).ToRotation() + MathHelper.PiOver4;
        if (!hitting || stopped) return;
        if (Local && Age < lastStep) p.GetModPlayer<RamPlayer>().Queue(this);
        if (!Main.dedServ) {
            Lighting.AddLight(head, .28f, .10f, .43f);
            Vector2 side = new(-Aim.Y, Aim.X);
            for (int i = -1; i <= 1; i += 2)
                MaceFx.Spark(head + side * (i * HitRadius * .72f), -Aim * 4f + side * i, i == 1, 1.2f);
            if (Age == lastStep) MaceFx.Burst(head, 10, 3.5f);
        }
    }

    // Apply the swept displacement at the same point as the spear, before vanilla collision.
    private void DriveRush(Player p)
    {
        if (stopped || !Local || !Current(p) || p != Owner || !p.active || !RamPlayer.CanSlam(p) ||
            p.HeldItem.type != ModContent.ItemType<IronwakeMace>() || Age >= lastStep) return;
        int tick = (int)Age;
        Vector2 travel = Aim * (RushAt(tick + 1) - RushAt(tick));
        float clear = WeaponTerrain.ClearFraction(p.position, travel, p.width, p.height);
        rushFrom = p.MountedCenter;
        Vector2 step = travel * clear;
        p.position += step;
        p.velocity = Vector2.Zero;
        p.jump = 0;
        p.fallStart = (int)(p.position.Y / 16);
        if (step.LengthSquared() > .01f) p.GetModPlayer<RamPlayer>().Crossed(this);
        if (clear < 1f) {
            bodyBlocked = true;
            bool blockX = WeaponTerrain.ClearFraction(p.position, new Vector2(travel.X, 0), p.width, p.height) < 1f;
            bool blockY = WeaponTerrain.ClearFraction(p.position, new Vector2(0, travel.Y), p.width, p.height) < 1f;
            contactFace = BlastFrames.Resolve(travel.X, travel.Y, blockX, blockY);
            lastStep = tick + 1;
            Projectile.netUpdate = true;
        }
        if (Main.netMode == NetmodeID.MultiplayerClient && (tick + 1 == lastStep || tick % 3 == 2))
            NetMessage.SendData(MessageID.PlayerControls, -1, -1, null, p.whoAmI);
    }

    // The hammer keeps moving. Each wave stays where the hit occurred and shares
    // the swing's health-pool ledger, so overlapping rings never stack damage.
    private bool directRushHit;
    private List<(int Tick, Vector2 At)> rushWaves;
    private int lastWaveTick = -1;
    private Vector2 lastWaveAt;
    // Age stops advancing on terrain contact, but earlier enemy waves must still expire.
    private int RushClock => (int)Age + (stopped ? ringAge : 0);
    private bool RushWaveActive => Rushing && rushWaves != null && RushClock - lastWaveTick <= PulseTicks;

    private bool RushContact(Rectangle target) => hitting && (!stopped || ringAge == 0) &&
        MaceGeometry.Sweep(rushFrom, Projectile.Center, HitRadius, target) &&
        ClearBlastPath(Owner.MountedCenter, target);

    private void StartRushWave(Vector2 target)
    {
        // Several enemies touched on the same simulation tick share one blast.
        if (!Local || (int)Age <= lastWaveTick) return;
        Vector2 stroke = Projectile.Center - rushFrom;
        float t = Vector2.Dot(target - rushFrom, stroke) / Math.Max(.001f, stroke.LengthSquared());
        lastWaveAt = rushFrom + stroke * Math.Clamp(t, 0f, 1f);
        lastWaveTick = (int)Age;
        (rushWaves ??= new()).Add((lastWaveTick, lastWaveAt));
        BlastSystem.Emit(lastWaveAt, SolidFace.None, BlastRadius, 0, drawRing: true);
        Projectile.netUpdate = true;
    }

    private bool RushWaveHits(Rectangle target, out Vector2 origin)
    {
        origin = stopped ? epicenter : Owner.Center;
        if (!RushWaveActive) return false;
        // Do not let the expanding front steal a later direct hit and its forced launch.
        if (!stopped && Age < lastStep && MaceGeometry.Sweep(Projectile.Center,
            Projectile.Center + Aim * (RushAt(lastStep) - RushAt((int)Age)), HitRadius, target)) return false;
        foreach (var wave in rushWaves) {
            int elapsed = RushClock - wave.Tick;
            // Start on the next update so NPC slot order cannot affect the first hit.
            if (elapsed <= 0 || elapsed > PulseTicks ||
                !MaceGeometry.Disc(wave.At, Front(elapsed, BlastRadius), target) ||
                !ClearBlastPath(wave.At, target)) continue;
            origin = wave.At;
            return true;
        }
        return false;
    }

    // Only damage-confirmed contacts can request an impulse. Send slot and type, never
    // a client-provided NPC velocity. Normal NPC updates carry movement to spectators.
    private List<(byte Slot, int Type)> contacts;
    private void LaunchEnemy(NPC target, NPC root)
    {
        if (!Enemy(root)) return;
        MaceImpulse.Apply(root, Aim);
        if (!Main.dedServ) MaceFx.Burst(target.Center, 9, 4f);
        if (Local && Main.netMode == NetmodeID.MultiplayerClient) {
            contacts ??= new();
            contacts.Add(((byte)target.whoAmI, target.type));
            Projectile.netUpdate = true;
        }
    }

    private void WriteRush(BinaryWriter w)
    {
        w.Write(committed);
        w.Write((byte)holdTicks);
        w.Write((byte)lastStep);
        w.Write((byte)(lastWaveTick + 1));
        if (lastWaveTick >= 0) w.WriteVector2(lastWaveAt);
        int count = Math.Min(contacts?.Count ?? 0, Main.maxNPCs);
        w.Write((byte)count);
        for (int i = 0; i < count; i++) {
            w.Write(contacts[i].Slot);
            w.Write(contacts[i].Type);
        }
        contacts?.Clear();
    }

    private void ReadRush(BinaryReader r)
    {
        syncClock = 0;
        committed = r.ReadBoolean();
        holdTicks = Math.Clamp((int)r.ReadByte(), 0, BraceTicks);
        lastStep = Math.Clamp((int)r.ReadByte(), 1, RushTicks);
        // Relay only the latest visual. A received position cannot create damage or knockback.
        int tick = r.ReadByte() - 1;
        if (tick >= 0) {
            Vector2 at = r.ReadVector2();
            if (!Local && Rushing && committed && holdTicks == BraceTicks && tick > lastWaveTick &&
                tick <= lastStep && Age >= tick && Age <= lastStep + RushRecovery &&
                Vector2.DistanceSquared(at, Projectile.Center) <= 512f * 512f) {
                lastWaveTick = tick;
                lastWaveAt = at;
                BlastSystem.Emit(at, SolidFace.None, BlastRadius, RushClock - tick, drawRing: true);
            }
        }
        int count = r.ReadByte();
        for (int i = 0; i < count; i++) {
            int slot = r.ReadByte(), type = r.ReadInt32();
            if (Main.netMode != NetmodeID.Server || !Rushing || !committed || holdTicks < BraceTicks ||
                !float.IsFinite(Age) || Age < 0 || Age > lastStep + 1 || slot >= Main.maxNPCs ||
                (uint)Projectile.owner >= Main.maxPlayers || !Owner.active || Owner.dead ||
                Owner.HeldItem.type != ModContent.ItemType<IronwakeMace>()) continue;
            NPC target = Main.npc[slot];
            if (!Enemy(target) || target.type != type) continue;
            NPC root = Pool(target);
            Vector2 at = Owner.MountedCenter;
            // Allow for the three ticks between position updates, but never hit through a wall.
            if (!Enemy(root) || !float.IsFinite(Aim.X) || !float.IsFinite(Aim.Y) ||
                !MaceGeometry.Sweep(at - Aim * 48f, at + Aim * 175f, HitRadius + 16f, target.Hitbox) ||
                !ClearBlastPath(at, target.Hitbox) || !paid.Add(root)) continue;
            MaceImpulse.Apply(root, Aim);
        }
    }
}

// Some bosses replace velocity every AI tick. Sustain only the forward component
// briefly, leaving AI, gravity, collision flags, and normal knockback resistance intact.
public sealed class MaceImpulse : GlobalNPC
{
    public override bool InstancePerEntity => true;
    private Vector2 direction;
    private int ticks;

    public override void SetDefaults(NPC npc) => ticks = 0;

    internal static void Apply(NPC npc, Vector2 axis)
    {
        var force = npc.GetGlobalNPC<MaceImpulse>();
        force.direction = axis;
        force.ticks = 5;
        npc.velocity = axis * RamKnockbackSpeed;
        if (Main.netMode == NetmodeID.Server) npc.netUpdate = true;
    }

    public override void PostAI(NPC npc)
    {
        if (ticks == 0) return;
        if (!Enemy(npc)) {
            ticks = 0;
            return;
        }
        // Let go gradually over five ticks, regardless of the run meter.
        float minimum = RamKnockbackSpeed * (.5f + .1f * ticks);
        float deficit = minimum - Vector2.Dot(npc.velocity, direction);
        if (deficit > 0) npc.velocity += direction * deficit;
        if (--ticks == 0 && Main.netMode == NetmodeID.Server) npc.netUpdate = true;
    }
}

