using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace Ironwake.Content.Armor;

// ArmorColored preserves some of the source saturation. A gray base alone turns
// basic dyes pastel. Use a matched high-chroma source only for those dye passes.
// The game still selects and applies the dye, lighting, pose and draw order.
[Autoload(Side = ModSide.Client)]
public sealed class WhiteClothDyes : PlayerDrawLayer
{
    private Asset<Texture2D> hood, robe, hem, hoodMask, robeMask, hemMask;
    private Asset<Texture2D> fittedRobe, fittedHem, fittedRobeMask, fittedHemMask;
    private Asset<Texture2D> trimmedRobe, trimmedHem, trimmedRobeMask, trimmedHemMask;

    public override void Load()
    {
        const string path = "Content/Armor/";
        hood = Mod.Assets.Request<Texture2D>(path + "WhiteHood_Head");
        robe = Mod.Assets.Request<Texture2D>(path + "WhiteRobe_Body");
        hem = Mod.Assets.Request<Texture2D>(path + "WhiteRobe_Legs");
        hoodMask = Mod.Assets.Request<Texture2D>(path + "WhiteHood_Head_Dye");
        robeMask = Mod.Assets.Request<Texture2D>(path + "WhiteRobe_Body_Dye");
        hemMask = Mod.Assets.Request<Texture2D>(path + "WhiteRobe_Legs_Dye");
        fittedRobe = Mod.Assets.Request<Texture2D>(path + "WhiteHighCollarRobe_Body");
        fittedHem = Mod.Assets.Request<Texture2D>(path + "WhiteHighCollarRobe_Legs");
        fittedRobeMask = Mod.Assets.Request<Texture2D>(path + "WhiteHighCollarRobe_Body_Dye");
        fittedHemMask = Mod.Assets.Request<Texture2D>(path + "WhiteHighCollarRobe_Legs_Dye");
        trimmedRobe = Mod.Assets.Request<Texture2D>(path + "WhiteTrimmedRobe_Body");
        trimmedHem = Mod.Assets.Request<Texture2D>(path + "WhiteTrimmedRobe_Legs");
        trimmedRobeMask = Mod.Assets.Request<Texture2D>(path + "WhiteTrimmedRobe_Body_Dye");
        trimmedHemMask = Mod.Assets.Request<Texture2D>(path + "WhiteTrimmedRobe_Legs_Dye");
    }

    public override bool IsHeadLayer => true;

    public override Position GetDefaultPosition() => PlayerDrawLayers.AfterLastVanillaLayer;

    public override bool GetDefaultVisibility(PlayerDrawSet drawInfo)
    {
        Player player = drawInfo.drawPlayer;
        return (drawInfo.cHead != 0 && player.head == ModContent.GetInstance<WhiteHood>().Item.headSlot)
            || (drawInfo.cBody != 0 && (player.body == ModContent.GetInstance<WhiteRobe>().Item.bodySlot
                || player.body == ModContent.GetInstance<WhiteHighCollarRobe>().Item.bodySlot
                || player.body == ModContent.GetInstance<WhiteTrimmedRobe>().Item.bodySlot));
    }

    internal static bool UsesColorMask(Item dye) => dye?.type is
        (>= ItemID.RedDye and <= ItemID.PinkDye) or
        (>= ItemID.BrightRedDye and <= ItemID.BrightPinkDye) or
        ItemID.BrownDye or ItemID.BrightBrownDye;

    // Unloaded assets share a placeholder. Keep the original draw until both are ready.
    private static bool CanSwap(Texture2D drawn, Asset<Texture2D> source, Asset<Texture2D> mask) =>
        source.IsLoaded && mask.IsLoaded && drawn == source.Value;

    protected override void Draw(ref PlayerDrawSet drawInfo)
    {
        Player player = drawInfo.drawPlayer;
        bool head = drawInfo.cHead != 0 && UsesColorMask(player.dye[0]);
        bool body = drawInfo.cBody != 0 && UsesColorMask(player.dye[1]);
        if (!head && !body)
            return;

        var cache = drawInfo.DrawDataCache;
        for (int i = 0; i < cache.Count; i++)
        {
            DrawData draw = cache[i];
            if (head && draw.shader == drawInfo.cHead && CanSwap(draw.texture, hood, hoodMask))
                draw.texture = hoodMask.Value;
            else if (body && draw.shader == drawInfo.cBody && CanSwap(draw.texture, robe, robeMask))
                draw.texture = robeMask.Value;
            else if (body && draw.shader == drawInfo.cBody && CanSwap(draw.texture, hem, hemMask))
                draw.texture = hemMask.Value;
            else if (body && draw.shader == drawInfo.cBody && CanSwap(draw.texture, fittedRobe, fittedRobeMask))
                draw.texture = fittedRobeMask.Value;
            else if (body && draw.shader == drawInfo.cBody && CanSwap(draw.texture, fittedHem, fittedHemMask))
                draw.texture = fittedHemMask.Value;
            else if (body && draw.shader == drawInfo.cBody && CanSwap(draw.texture, trimmedRobe, trimmedRobeMask))
                draw.texture = trimmedRobeMask.Value;
            else if (body && draw.shader == drawInfo.cBody && CanSwap(draw.texture, trimmedHem, trimmedHemMask))
                draw.texture = trimmedHemMask.Value;
            else
                continue;

            cache[i] = draw;
        }
    }
}
