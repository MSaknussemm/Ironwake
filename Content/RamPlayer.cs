using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;

namespace Ironwake.Content;

public sealed class RamPlayer : ModPlayer
{
    internal RunMeter Meter;
    private float? lastX;
    internal MaceMotion MeterPausedBy;
    internal bool RightHeld { get; private set; }
    internal bool LeftHeld { get; private set; }
    private MaceMotion pending, crossing;
    private ulong crossingTick;

    public override void ProcessTriggers(TriggersSet triggersSet)
    {
        RightHeld = triggersSet.MouseRight;
        LeftHeld = triggersSet.MouseLeft;
    }

    // Contact protection covers only actual movement, never the windup or a blocked release.
    internal void Crossed(MaceMotion shot)
    {
        crossing = shot;
        crossingTick = Main.GameUpdateCount;
    }

    public override bool CanBeHitByNPC(NPC npc, ref int cooldownSlot) =>
        crossingTick != Main.GameUpdateCount || crossing?.Current(Player) != true ||
        Player.HeldItem.type != ModContent.ItemType<IronwakeMace>();

    internal static bool CanSlam(Player p) => !p.mount.Active && p.grappling[0] < 0 && !p.pulley &&
        !p.CCed && !p.dead && !p.noItems && !p.stoned && !p.frozen;

    internal void Queue(MaceMotion hammer) => pending = hammer;

    public override void PreUpdateMovement()
    {
        var current = pending;
        pending = null;
        current?.Drive(Player);
    }

    public override void UpdateDead() => ResetRun();

    private void ResetRun()
    {
        Meter.Clear();
        pending = crossing = null;
        lastX = null;
        MeterPausedBy = null;
    }

    public override void PostUpdate()
    {
        // Only the owning client accepts input. The chosen attack is synced via projectile.ai.
        if (Player.whoAmI != Main.myPlayer)
            return;
        if (Player.HeldItem.type != ModContent.ItemType<IronwakeMace>() ||
            Player.dead || Player.CCed || Player.noItems) {
            ResetRun();
            return;
        }

        float dx = Player.Center.X - (lastX ?? Player.Center.X);
        lastX = Player.Center.X;
        // Slots can be reused by the next ordinary swing before PostUpdate.
        if (MeterPausedBy?.Current(Player) == true) return;
        MeterPausedBy = null;
        int input = (Player.controlRight ? 1 : 0) - (Player.controlLeft ? 1 : 0);
        if (Meter.Advance(dx, input) && !Main.dedServ) {
            SoundEngine.PlaySound(SoundID.MaxMana with { Pitch = -0.45f, Volume = 0.62f }, Player.Center);
            MaceFx.Burst(Player.Center, 14, 3f);
        }
        if (Meter.Full && !Main.dedServ) {
            Lighting.AddLight(Player.Center, 0.13f, 0.045f, 0.195f);
            if (Main.GameUpdateCount % 4 == 0)
                MaceFx.Spark(Player.Center + new Vector2(-Player.direction * 9, 10 * Player.gravDir),
                    new Vector2(-Player.velocity.X * 0.32f, -0.6f * Player.gravDir), true, 0.9f);
        }
    }
}

// Draw in world space so the five links follow the character at any UI scale.
public sealed class RunGauge : ModSystem
{
    public override void PostDrawTiles()
    {
        if (Main.gameMenu || Main.dedServ)
            return;
        Player p = Main.LocalPlayer;
        var meter = p.GetModPlayer<RamPlayer>().Meter;
        float ratio = meter.Distance / RamRules.ChargeDistance;
        if (!p.active || p.dead || ratio <= 0 || p.HeldItem.type != ModContent.ItemType<IronwakeMace>())
            return;
        Main.spriteBatch.Begin(Microsoft.Xna.Framework.Graphics.SpriteSortMode.Deferred,
            Microsoft.Xna.Framework.Graphics.BlendState.AlphaBlend,
            Microsoft.Xna.Framework.Graphics.SamplerState.PointClamp, null, null, null,
            Main.GameViewMatrix.TransformationMatrix);
        Vector2 pos = p.MountedCenter - Main.screenPosition + new Vector2(-16, -34 * p.gravDir + p.gfxOffY);
        MaceFx.Meter(pos, ratio, meter.TimeLeft);
        Main.spriteBatch.End();
    }
}
