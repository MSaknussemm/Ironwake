using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;
using Ironwake.Content.Warlock;

namespace Ironwake.Content.Armor;

[Autoload(Side = ModSide.Client)]
public sealed class TealCopperReflections : PlayerDrawLayer
{
    // The first two strips are running angles. The last six paint a traveling
    // highlight on the standing armor. Each strip has one normal body sheet
    // and a 40px column with the first head and leg frames in that order.
    private const int BodyWidth = 360, StripHeight = 224, FrameHeight = 56;
    private const int IdlePeriod = 144, TicksPerFrame = 8, IdleFrames = 6;
    private Asset<Texture2D> head, body, legs, reflections;

    internal static int IdleFrame
    {
        get
        {
            int step = (int)(Main.GameUpdateCount % IdlePeriod) / TicksPerFrame;
            return step < IdleFrames ? step : -1;
        }
    }

    public override void Load()
    {
        const string path = "Content/Armor/TealCopper";
        head = Mod.Assets.Request<Texture2D>(path + "Faceguard_Head");
        body = Mod.Assets.Request<Texture2D>(path + "Cuirass_Body");
        legs = Mod.Assets.Request<Texture2D>(path + "Greaves_Legs");
        reflections = Mod.Assets.Request<Texture2D>(path + "Reflections");
    }

    public override Position GetDefaultPosition() => PlayerDrawLayers.AfterLastVanillaLayer;

    public override bool GetDefaultVisibility(PlayerDrawSet drawInfo)
    {
        Player player = drawInfo.drawPlayer;
        return player.body == ModContent.GetInstance<WarlockCuirass>().Item.bodySlot
            || player.head == ModContent.GetInstance<WarlockFaceguard>().Item.headSlot
            || player.legs == ModContent.GetInstance<WarlockGreaves>().Item.legSlot;
    }

    protected override void Draw(ref PlayerDrawSet drawInfo)
    {
        Player player = drawInfo.drawPlayer;
        if (!reflections.IsLoaded || player.bodyFrame.Height <= 0)
            return;

        int pose = player.bodyFrame.Y / player.bodyFrame.Height;
        int strip;
        if (pose == 0 && player.legFrame.Y == 0)
        {
            int step = IdleFrame;
            if (step < 0)
                return;
            strip = 2 + step;
        }
        else
        {
            // Head and greaves already have separate frames during movement.
            // The composite torso normally reuses the same plate for every step.
            strip = pose switch
            {
                1 or 2 or 7 or 8 or 9 => 0,
                4 or 5 or 14 or 15 or 16 => 1,
                _ => -1
            };
            if (strip < 0)
                return;
        }

        // Only redirect the suit's own sprites. Lighting, dye shaders, clipping,
        // arm order, origin and facing are left exactly as Terraria prepared them.
        // In social slots each piece independently uses its unlit frame.
        bool staticHead = player.armor[10]?.ModItem is WarlockFaceguard;
        bool staticBody = player.armor[11]?.ModItem is WarlockCuirass;
        bool staticLegs = player.armor[12]?.ModItem is WarlockGreaves;
        var cache = drawInfo.DrawDataCache;
        for (int i = 0; i < cache.Count; i++)
        {
            DrawData draw = cache[i];
            if (draw.sourceRect is not Rectangle rect)
                continue;

            if (body.IsLoaded && draw.texture == body.Value)
            {
                if (staticBody || rect.Right > BodyWidth || rect.Bottom > StripHeight)
                    continue;
            }
            else if (strip >= 2 && rect.Bottom <= FrameHeight && rect.Right <= 40)
            {
                if (!staticLegs && legs.IsLoaded && draw.texture == legs.Value)
                    rect.Y += FrameHeight;
                else if (staticHead || !head.IsLoaded || draw.texture != head.Value)
                    continue;
                rect.X += BodyWidth;
            }
            else
                continue;

            rect.Y += strip * StripHeight;
            draw.texture = reflections.Value;
            draw.sourceRect = rect;
            cache[i] = draw;
        }
    }
}
