using Ironwake.Content.Warlock;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace Ironwake.Content.Armor;

[AutoloadEquip(EquipType.Head)]
public sealed class IronFaceguard : WarlockHeadpiece
{
    public override void SetDefaults()
    {
        base.SetDefaults();
        Item.defense = 3;
        Item.value = Item.sellPrice(silver: 6);
    }

    public override void AddRecipes() => CreateRecipe()
        .AddRecipeGroup(RecipeGroupID.IronBar, 3)
        .AddTile(TileID.WorkBenches)
        .Register();
}

[Autoload(Side = ModSide.Client)]
public sealed class IronFaceguardFinish : PlayerDrawLayer
{
    private Asset<Texture2D> head, mask, glints;

    public override void Load()
    {
        const string path = "Content/Armor/IronFaceguard";
        head = Mod.Assets.Request<Texture2D>(path + "_Head");
        mask = Mod.Assets.Request<Texture2D>(path + "_Head_Dye");
        glints = Mod.Assets.Request<Texture2D>(path + "_Reflections");
    }

    public override bool IsHeadLayer => true;

    public override Position GetDefaultPosition() => PlayerDrawLayers.AfterLastVanillaLayer;

    public override bool GetDefaultVisibility(PlayerDrawSet drawInfo) =>
        drawInfo.drawPlayer.head == ModContent.GetInstance<IronFaceguard>().Item.headSlot;

    protected override void Draw(ref PlayerDrawSet drawInfo)
    {
        Player player = drawInfo.drawPlayer;
        bool colored = drawInfo.cHead != 0 && WhiteClothDyes.UsesColorMask(player.dye[0]);
        bool idle = player.bodyFrame.Y == 0 && player.legFrame.Y == 0 &&
            player.armor[10]?.ModItem is not IronFaceguard;
        int frame = idle && glints.IsLoaded ? TealCopperReflections.IdleFrame : -1;
        if (!head.IsLoaded || (frame < 0 && !colored))
            return;

        // Only replace the texture. Terraria retains its dye shader, hair and lighting.
        var cache = drawInfo.DrawDataCache;
        for (int i = 0; i < cache.Count; i++)
        {
            DrawData draw = cache[i];
            if (draw.texture != head.Value)
                continue;

            bool tint = colored && draw.shader == drawInfo.cHead;
            if (frame >= 0 && draw.sourceRect is Rectangle rect && rect.Right <= 40 && rect.Bottom <= 56)
            {
                // The second column holds the matching basic-dye source.
                rect.X += tint ? 40 : 0;
                rect.Y += frame * 56;
                draw.sourceRect = rect;
                draw.texture = glints.Value;
            }
            else if (tint && mask.IsLoaded)
                draw.texture = mask.Value;
            else
                continue;

            cache[i] = draw;
        }
    }
}
