using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.Graphics.Effects;
using Terraria.Graphics.Shaders;
using Terraria.ModLoader;
using Terraria.UI;

namespace Ironwake.Content.Warlock;

[Autoload(Side = ModSide.Client)]
public sealed class WarlockSight : ModSystem
{
    private const string Key = "Ironwake:WarlockSight";
    private Filter filter;
    private Asset<Effect> effect;
    private float fade;
    private bool unavailable;

    public override void PostUpdateEverything()
    {
        if (Main.gameMenu) return;
        var p = Main.LocalPlayer;
        var user = p.GetModPlayer<WarlockPlayer>();
        bool black = user.EmberDeath && p.dead;
        float target = user.Burning && !p.dead ? WarlockState.Missing(p.statLife, p.statLifeMax2) : 0f;
        fade = black ? 1f : MathHelper.Clamp(target, fade - .045f, fade + .045f);

        bool visible = fade > 0 || user.Burning;
        if (!visible) {
            foreach (var q in Main.ActiveProjectiles) {
                if (q.ModProjectile is not (AlchemicalRift or BlinkGate)) continue;
                if (OnScreen(q.Center) || q.ModProjectile is BlinkGate g && OnScreen(g.Destination)) {
                    visible = true;
                    break;
                }
            }
        }
        if (Main.drawToScreen || !visible || !EnsureEffect()) {
            Deactivate();
            return;
        }

        if (!filter.IsActive()) Filters.Scene.Activate(Key, p.Center);
    }

    // Lazy creation on the game thread, never on a server or a mod loader worker.
    private bool EnsureEffect()
    {
        if (unavailable) return false;
        if (filter != null) return true;
        try {
            effect = Mod.Assets.Request<Effect>("Content/Warlock/WarlockSight", AssetRequestMode.ImmediateLoad);
            filter = new Filter(new WarlockShader(effect, this), EffectPriority.VeryHigh);
            Filters.Scene[Key] = filter;
            return true;
        }
        catch (Exception ex) {
            unavailable = true;
            Mod.Logger.Warn("Warlock screen filter unavailable. Using the opacity fallback.", ex);
            return false;
        }
    }

    private static bool OnScreen(Vector2 at) =>
        at.X >= Main.screenPosition.X - 160 && at.Y >= Main.screenPosition.Y - 160 &&
        at.X < Main.screenPosition.X + Main.screenWidth + 160 &&
        at.Y < Main.screenPosition.Y + Main.screenHeight + 160;

    private void Deactivate()
    {
        if (filter?.IsActive() == true) Filters.Scene.Deactivate(Key);
    }

    public override void OnWorldUnload()
    {
        fade = 0;
        Deactivate();
    }

    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        if (Main.gameMenu) return;
        var player = Main.LocalPlayer;
        var user = player.GetModPlayer<WarlockPlayer>();
        bool black = player.dead && user.EmberDeath;
        if (!black && (fade <= 0 || (!unavailable && !Main.drawToScreen && filter?.IsVisible() == true))) return;
        // Leave the death message, respawn timer and controls legible above the dark world.
        layers.Insert(0, new LegacyGameInterfaceLayer("Ironwake: World embers", () => {
            float opacity = black ? 1f : .24f * fade + .60f * fade * fade * fade;
            Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(0, 0, Main.screenWidth, Main.screenHeight),
                MaceGeometry.Pixel, Color.Black * opacity);
            return true;
        }, InterfaceScaleType.None));
    }

    private sealed class WarlockShader : ScreenShaderData
    {
        private readonly WarlockSight owner;
        private readonly EffectParameter[] lenses = new EffectParameter[6];
        private int count;

        internal WarlockShader(Asset<Effect> fx, WarlockSight owner) : base(fx, "WarlockSight")
        {
            this.owner = owner;
            for (int i = 0; i < lenses.Length; ++i) lenses[i] = fx.Value.Parameters["lens" + i];
        }

        private void Add(Vector2 center, float radius, float strength)
        {
            if (count >= lenses.Length || strength == 0) return;
            Vector2 screen = Vector2.Transform(center - Main.screenPosition, Main.GameViewMatrix.TransformationMatrix);
            radius *= Main.GameViewMatrix.Zoom.X;
            if (screen.X < -radius || screen.Y < -radius || screen.X > Main.screenWidth + radius ||
                screen.Y > Main.screenHeight + radius) return;
            lenses[count++].SetValue(new Vector4(screen, 1f / (radius * radius), strength));
        }

        private static float Envelope(int age, int left) => Math.Clamp(Math.Min((age + 1) / 7f, left / 9f), 0, 1);

        public override void Apply()
        {
            count = 0;
            foreach (var q in Main.ActiveProjectiles) {
                if (q.ModProjectile is AlchemicalRift) {
                    int age = WarlockState.RiftTime - q.timeLeft;
                    float strength = .46f + .07f * MathF.Cos(age * .28f);
                    Add(q.Center, 118, strength * Envelope(age, q.timeLeft));
                }
                else if (q.ModProjectile is BlinkGate gate) {
                    int tick = gate.Frame;
                    Add(q.Center, 78, .45f * Envelope(tick, WarlockState.Transfer + 6 - tick));
                    Add(gate.Destination, 78, -.45f * Envelope(tick - WarlockState.ExitOpens,
                        WarlockState.GateTime - tick));
                }
            }
            while (count < lenses.Length) lenses[count++].SetValue(Vector4.Zero);
            float f = owner.fade;
            float dark = Main.LocalPlayer.dead && Main.LocalPlayer.GetModPlayer<WarlockPlayer>().EmberDeath ?
                1f : .74f * f * f * f;
            Shader.Parameters["sceneSize"].SetValue(new Vector2(Main.screenWidth, Main.screenHeight));
            Shader.Parameters["ash"].SetValue(new Vector2(MathF.Min(1f, 1.15f * f), dark));
            base.Apply();
        }
    }
}
