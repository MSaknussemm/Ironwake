using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace Ironwake.Content.Warlock;

public sealed class WarlockPlayer : ModPlayer
{
    internal WarlockState State { get; private set; }
    internal bool Equipped;
    internal DashWake Wake;
    private ShadowTrail shades;
    internal bool ShadowActive => Equipped && DisplayCharge == 0 && !Player.dead && !Player.invis &&
        !Player.mount.Active && !InTransit;
    private byte remoteCharge = WarlockState.Capacity;
    internal int DisplayCharge => Local ? State.Charges : remoteCharge;
    internal BlinkGate Gate;
    private bool InTransit => Gate?.ActiveFor(Player) == true;
    internal float Appearance => InTransit ? WarlockState.BlinkScale(Gate.Frame) : 1f;
    private bool blink, rift, ignite;
    private bool syncInitialLife;
    private int dashPower = -1;
    private bool resolvingDash;
    private bool Local => Player.whoAmI == Main.myPlayer && !Main.dedServ;
    internal bool Burning => State?.Burning > 0;
    internal bool EmberDeath { get; private set; }
    private bool drainKill;
    internal bool Dashing => dashPower >= 0 && Player.dashDelay < 0;

    public override void Initialize() => State = new();
    public override void OnEnterWorld()
    {
        State = new();
        blink = rift = ignite = false;
        syncInitialLife = Main.netMode == NetmodeID.MultiplayerClient;
        EmberDeath = drainKill = false;
        shades = null;
        Wake = null;
        dashPower = -1;
        resolvingDash = false;
        Gate = null;
    }
    public override void ResetEffects() => Equipped = false;

    public override void OnRespawn() => EmberDeath = false;

    private PlayerDeathReason EmberReason() => PlayerDeathReason.ByCustomReason(
        NetworkText.FromKey("Mods.Ironwake.Warlock.Death", Player.name));

    public override bool PreKill(double damage, int hitDirection, bool pvp, ref bool playSound,
        ref bool genDust, ref PlayerDeathReason damageSource)
    {
        if (Local && (Burning || drainKill)) damageSource = EmberReason();
        return true;
    }

    public override void Kill(double damage, int hitDirection, bool pvp, PlayerDeathReason damageSource)
    {
        if (Local) EmberDeath = Burning || drainKill;
    }

    public override void UpdateDead()
    {
        Equipped = blink = rift = ignite = false;
        CancelDash();
        shades = null;
        Wake = null;
        Gate = null;
        State.ResetBurn();
    }

    public override void ProcessTriggers(TriggersSet triggersSet)
    {
        blink = WarlockKeys.Blink.JustPressed;
        rift = WarlockKeys.Rift.JustPressed;
        ignite = WarlockKeys.Flame.JustPressed;
    }

    // Only the cosmetic counter is replicated. Remote values never pay for an ability.
    public override void CopyClientState(ModPlayer targetCopy) =>
        ((WarlockPlayer)targetCopy).remoteCharge = (byte)State.Charges;

    public override void SendClientChanges(ModPlayer clientPlayer)
    {
        if (((WarlockPlayer)clientPlayer).remoteCharge != State.Charges) SyncPlayer(-1, -1, false);
    }

    public override void SyncPlayer(int toWho, int fromWho, bool newPlayer)
    {
        var packet = Mod.GetPacket();
        packet.Write((byte)Player.whoAmI);
        packet.Write((byte)DisplayCharge);
        packet.Send(toWho, fromWho);
    }

    internal static void ReceiveCharge(System.IO.BinaryReader reader, int sender)
    {
        int index = reader.ReadByte();
        byte charge = reader.ReadByte();
        if (Main.netMode == NetmodeID.Server) index = sender;
        if ((uint)index >= Main.maxPlayers || charge > WarlockState.Capacity || !Main.player[index].active) return;
        var w = Main.player[index].GetModPlayer<WarlockPlayer>();
        w.remoteCharge = charge;
        if (Main.netMode == NetmodeID.Server) w.SyncPlayer(-1, sender, false);
    }

    public override void PostUpdateEquips()
    {
        if (!Local) return;
        // Stopping is always available, even after removing the set or being stunned.
        if (ignite && Burning) {
            ignite = false;
            State.Extinguish();
            foreach (var shot in Main.ActiveProjectiles)
                if (shot.owner == Player.whoAmI && shot.ModProjectile is DarkFlame) shot.Kill();
            if (Main.netMode == NetmodeID.MultiplayerClient)
                NetMessage.SendData(MessageID.PlayerLifeMana, number: Player.whoAmI);
        }
        if (dashPower >= 0 && (!Equipped || !RamPlayer.CanSlam(Player) || InTransit))
            CancelDash();
        if (Equipped && !Player.dead) {
            // Another client can still have the default 100 HP after our initial spawn.
            if (syncInitialLife) {
                syncInitialLife = false;
                NetMessage.SendData(MessageID.PlayerLifeMana, number: Player.whoAmI);
            }
            if (State.Recover()) {
                SoundEngine.PlaySound(SoundID.MaxMana with { Volume = .4f, Pitch = .25f }, Player.Center);
                WarlockFx.Burst(Player.Center, 10, 2f);
            }

            bool startedBlink = false;
            if (!Player.CCed && !Player.noItems && !Main.mapFullscreen) {
                if (ignite && !Burning && Spawn<DarkFlame>(Player.Center, 1))
                    State.Ignite(Player.statLife, Player.statLifeMax2);
                if (blink && !InTransit) startedBlink = BeginBlink(Main.MouseWorld);
                if (rift && State.Charges > 0 && ValidCursor(Main.MouseWorld) &&
                    Spawn<AlchemicalRift>(Main.MouseWorld, WarlockState.RiftCut)) State.Spend();
            }
            Player.GetDamage(DamageClass.Generic) *= State.Multiplier(Player.statLife, Player.statLifeMax2);
            float depleted = State.Charges == 0 ? WarlockState.DepletedSpeedBonus : 0f;
            Player.moveSpeed += depleted;
            // Compare the original caps before Terraria applies moveSpeed to maxRunSpeed.
            // Otherwise a faster walk can accidentally disable the bonus on running boots.
            if (!Player.mount.Active && Player.accRunSpeed > Player.maxRunSpeed)
                Player.accRunSpeed *= 1f + WarlockState.SpeedBonus + depleted;
            Player.dashType = !startedBlink && !InTransit && RamPlayer.CanSlam(Player)
                ? WarlockState.DashType(Dashing ? dashPower : State.Charges) : 0;
        }
        blink = rift = ignite = false;
    }

    private bool Spawn<T>(Vector2 position, int damage = 0, float a = 0, float b = 0, float knockback = 0) where T : ModProjectile =>
        Projectile.NewProjectile(Player.GetSource_Misc("CosmicWarlock"), position, Vector2.Zero,
            ModContent.ProjectileType<T>(), damage, knockback, Player.whoAmI, a, b) < Main.maxProjectiles;

    public override bool ConsumableDodge(Player.HurtInfo info)
    {
        if (!Local || !Equipped || Player.dead || !info.Dodgeable || info.Damage <= 0 ||
            !State.Spend()) return false;
        Player.SetImmuneTimeForAllTypes(Player.longInvince ? 90 : 60);
        Spawn<CopperWard>(Player.Center);
        return true;
    }

    private bool ValidCursor(Vector2 at) =>
        WorldGen.InWorld((int)at.X >> 4, (int)at.Y >> 4, 10) &&
        Vector2.DistanceSquared(at, Player.Center) <= 1200f * 1200f;

    private bool CanBlinkTo(Vector2 cursor, out Vector2 to)
    {
        to = (cursor - Player.Size * .5f).Floor();
        if (!Equipped || !RamPlayer.CanSlam(Player) || State.Charges == 0 ||
            !ValidCursor(cursor) || Vector2.DistanceSquared(to, Player.position) < 16f ||
            Collision.SolidCollision(to, Player.width, Player.height)) return false;
        int x = (int)cursor.X >> 4, y = (int)cursor.Y >> 4;
        if (!NPC.downedPlantBoss && (Main.remixWorld || y > Main.worldSurface) &&
            Main.tile[x, y].WallType == WallID.LihzahrdBrickUnsafe) return false;
        return CombinedHooks.CanBeTeleportedTo(Player, to, x, y, "TeleportRod");
    }

    private bool BeginBlink(Vector2 cursor)
    {
        if (!CanBlinkTo(cursor, out _) || !Spawn<BlinkGate>(Player.Center, 0, cursor.X, cursor.Y))
            return false;
        CancelDash();
        return true;
    }

    // The entrance and exit are already visible. Recheck solids and charges at transfer.
    internal bool CompleteBlink(Vector2 cursor)
    {
        if (!Local || !CanBlinkTo(cursor, out Vector2 to)) return false;
        Vector2 from = Player.Center;
        Player.Teleport(to, TeleportationStyleID.RodOfDiscord);
        if (Player.Center == from) return false;
        State.Spend();
        Player.velocity = Vector2.Zero;
        Player.fallStart = (int)Player.position.Y / 16;
        if (Main.netMode == NetmodeID.MultiplayerClient)
            NetMessage.SendData(MessageID.TeleportEntity, -1, -1, null, 0, Player.whoAmI,
                Player.position.X, Player.position.Y, TeleportationStyleID.RodOfDiscord);
        return true;
    }

    public override void TransformDrawData(ref PlayerDrawSet drawInfo)
    {
        if (drawInfo.headOnlyRender || Main.gameMenu || Player.dead) return;
        if (ShadowActive && Vector2.DistanceSquared(drawInfo.Position, Player.position) < 32 * 32) {
            shades ??= new ShadowTrail();
            shades.Draw(ref drawInfo, Main.GameUpdateCount, Main.screenPosition);
        }
        if (!InTransit) return;
        float scale = Appearance;
        if (scale >= 1) return;
        // Transform the actual equipment layers as a unit, without changing hitboxes.
        Vector2 pivot = drawInfo.Position + Player.Size * .5f - Main.screenPosition;
        float angle = (1 - scale) * (Gate.Frame < WarlockState.Transfer ? .65f : -.65f);
        var cache = drawInfo.DrawDataCache;
        for (int i = 0; i < cache.Count; i++) {
            var piece = cache[i];
            piece.color *= Math.Min(1f, scale * 2);
            if (!piece.useDestinationRectangle) {
                piece.position = pivot + (piece.position - pivot).RotatedBy(angle) * scale;
                piece.scale *= scale;
                piece.rotation += angle;
            }
            cache[i] = piece;
        }
    }

    private void CancelDash()
    {
        if (Dashing) {
            Player.dashDelay = Player.dashTime = Player.dash = 0;
            float limit = Math.Max(Player.maxRunSpeed, Player.accRunSpeed);
            Player.velocity.X = Math.Clamp(Player.velocity.X, -limit, limit);
            Player.solarDashing = Player.solarDashConsumedFlare = false;
        }
        dashPower = -1;
    }

    // Use the native Solar dash from start through braking. Native melee collision and
    // SolarCounter are the only damage sources. Never grant immunity from the trail.
    internal static void DashMovement(On_Player.orig_DashMovement orig, Player p)
    {
        if (p.whoAmI != Main.myPlayer || !p.TryGetModPlayer<WarlockPlayer>(out var w) || !w.Equipped) {
            orig(p);
            return;
        }
        int power = w.State.Charges;
        bool starting = p.dashDelay == 0 && p.dashType == WarlockState.DashType(power);
        bool solar = w.Dashing && p.dash == WarlockState.Solar && w.dashPower > 0;
        int extra = solar ? WarlockState.ExtraDashDamage(w.dashPower) : 0;
        // Apply the extra base damage only inside the engine's Solar calculation, before
        // melee modifiers, so the direct hit and the counter use the same damage.
        w.resolvingDash = solar;
        float baseDamage = 0;
        if (extra != 0) {
            baseDamage = p.GetDamage(DamageClass.Melee).Base;
            p.GetDamage(DamageClass.Melee).Base = baseDamage + extra;
        }
        try { orig(p); }
        finally {
            if (extra != 0) p.GetDamage(DamageClass.Melee).Base = baseDamage;
            w.resolvingDash = false;
        }
        if (starting && p.dashDelay < 0 && p.dash == WarlockState.DashType(power)) {
            w.dashPower = power;
            p.velocity.X *= WarlockState.LaunchScale(power);
            w.Spawn<WarlockRush>(p.Center, 0, Math.Sign(p.velocity.X), power);
        }
        else if (p.dashDelay >= 0 && w.dashPower >= 0) {
            w.dashPower = -1;
            p.solarDashing = p.solarDashConsumedFlare = false;
        }
    }

    public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
    {
        if (!resolvingDash || Main.dedServ) return;
        Vector2 contact = target.Hitbox.ClosestPointInRect(Player.Center);
        WarlockParticles.Pool.Impact(contact, new Vector2(Math.Sign(Player.velocity.X), 0), 6 + dashPower * 3);
        if (dashPower >= 5) WarlockFx.Burst(contact, dashPower * 2, dashPower);
    }

    // Keep a descending ceiling across hurt, regeneration, item and projectile update phases.
    // The life cost continues until explicitly stopped, even if the set is removed.
    internal void LockLife()
    {
        if (Local && Burning && !Player.dead) Player.statLife = State.ClampLife(Player.statLife);
    }

    public override void PreUpdate() => LockLife();
    public override void OnHurt(Player.HurtInfo info) => LockLife();
    public override void PostHurt(Player.HurtInfo info) => LockLife();
    public override void PostUpdate()
    {
        LockLife();
        if (Main.dedServ) return;
        Wake?.Update();
        if (!ShadowActive) shades?.Clear();
        if (!Equipped || DisplayCharge < 4 || Player.invis || Player.dead) return;
        float strength = (DisplayCharge - 3) * Appearance;
        Lighting.AddLight(Player.MountedCenter, new Vector3(.075f, .044f, .026f) * strength);
    }

    // Remote players run vanilla regeneration between life packets. Use the
    // replicated projectile to suppress that prediction, even with the set off.
    private bool SuppressRegen => Burning ||
        (!Local && Player.ownedProjectileCounts[ModContent.ProjectileType<DarkFlame>()] > 0);

    public override void UpdateLifeRegen()
    {
        if (!SuppressRegen) return;
        Player.lifeRegen = Math.Min(0, Player.lifeRegen);
        Player.lifeRegenCount = Math.Min(0, Player.lifeRegenCount);
        Player.lifeRegenTime = 0;
    }

    public override void NaturalLifeRegen(ref float regen)
    {
        if (SuppressRegen) regen = 0f;
    }

    public override void GetHealLife(Item item, bool quickHeal, ref int healValue)
    {
        if (Burning) healValue = 0;
    }

    public override bool CanUseItem(Item item) => !Burning || item.healLife <= 0;

    public override bool ModifyNurseHeal(NPC nurse, ref int health, ref bool removeDebuffs, ref string chatText)
    {
        if (!Burning) return true;
        chatText = Language.GetTextValue("Mods.Ironwake.Warlock.NoHealing");
        return false;
    }

    internal void EndFrame()
    {
        if (!Burning) return;
        int before = Player.statLife;
        Player.statLife = State.Burn(before);
        if (Player.statLife <= 0) {
            // Burn may have used the final tick. Only a confirmed death locks the screen.
            drainKill = true;
            try { Player.KillMe(EmberReason(), Math.Max(1, before), 0); }
            finally { drainKill = false; }
            if (Player.dead) return;

            // Journey invincibility or a revival hook prevented death. Release the
            // depleted life ceiling and keep any life restored by the hook.
            State.Extinguish();
            Player.statLife = Math.Max(1, Player.statLife);
        }
        if (Main.netMode == NetmodeID.MultiplayerClient && State.Burning % 15 == 0)
            NetMessage.SendData(MessageID.PlayerLifeMana, number: Player.whoAmI);
    }
}

public sealed class WarlockHearts : GlobalItem
{
    public override bool CanPickup(Item item, Player player) =>
        item.type is not (ItemID.Heart or ItemID.CandyApple or ItemID.CandyCane) ||
        !player.GetModPlayer<WarlockPlayer>().Burning;
}
