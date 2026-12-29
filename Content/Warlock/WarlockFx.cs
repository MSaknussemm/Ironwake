using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace Ironwake.Content.Warlock;

internal static partial class WarlockFx
{
    private static void Box(Rectangle rectangle, Color color) =>
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, rectangle, MaceGeometry.Pixel, color);

    private static void Spark(Vector2 position, Vector2 velocity, Color color, float size)
    {
        var d = Dust.NewDustPerfect(position, DustID.TintableDustLighted, velocity, 15, color, size);
        d.noGravity = d.noLight = true;
    }

    internal static void Burst(Vector2 at, int count, float speed)
    {
        for (int i = 0; i < count; i++) {
            Vector2 dir = Unit(i * Tau / count);
            Spark(at + dir * 7, dir * speed * Main.rand.NextFloat(.5f, 1.25f),
                i % 3 == 0 ? Hot : Copper, Main.rand.NextFloat(.8f, 1.25f));
        }
    }

    internal static void Infall(Vector2 at, int age)
    {
        Vector2 dir = Unit(age * 2.4f);
        Spark(at + dir * WarlockState.RiftRadius, -dir * 5 + new Vector2(-dir.Y,dir.X) * 1.5f,
            age % 2 == 0 ? Teal : Copper, .95f);
    }
}

// Keep sparks in world space after the dash ends without extending its damage window.
public sealed class WarlockParticles : ModSystem
{
    internal static readonly SparkPool Pool = new();

    public override void OnWorldUnload() => Pool.Clear();

    public override void PostUpdateDusts()
    {
        if (!Main.dedServ) Pool.Update();
    }

    public override void PostDrawTiles()
    {
        if (Main.gameMenu || Main.dedServ) return;
        bool drawing = false;
        void Begin()
        {
            if (drawing) return;
            Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp,
                null, null, null, Main.GameViewMatrix.TransformationMatrix);
            drawing = true;
        }
        foreach (var actor in Main.ActivePlayers) {
            if (actor.dead || actor.invis) continue;
            var w = actor.GetModPlayer<WarlockPlayer>();
            if (!w.Equipped || (!w.ShadowActive && w.DisplayCharge < 4 && w.Wake?.Active != true)) continue;
            Vector2 at = actor.MountedCenter - Main.screenPosition + new Vector2(0, actor.gfxOffY);
            if (at.X < -300 || at.X > Main.screenWidth + 300 || at.Y < -160 || at.Y > Main.screenHeight + 160) continue;
            Begin();
            int tick = (int)(Main.GameUpdateCount % 1000000);
            if (w.ShadowActive) WarlockFx.Shade(at, tick, actor.gravDir, actor.velocity.X);
            else WarlockFx.Aura(at, w.DisplayCharge, tick, w.Appearance, orbit: w.Wake?.Active != true);
            w.Wake?.Draw(Main.screenPosition);
        }
        if (!Pool.Empty) {
            Begin();
            Pool.Draw(Main.screenPosition);
        }
        if (drawing) Main.spriteBatch.End();
    }
}
