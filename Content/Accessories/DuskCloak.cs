using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Ironwake.Content.Warlock;

namespace Ironwake.Content.Accessories;

[AutoloadEquip(EquipType.Wings)]
public sealed class DuskCloak : ModItem
{
    internal const int Starboard = ArmorIDs.Wing.LongTrailRainbowWings;

    public override void SetStaticDefaults()
    {
        Item.ResearchUnlockCount = 1;
        ArmorIDs.Wing.Sets.Stats[Item.wingSlot] = ArmorIDs.Wing.Sets.Stats[Starboard];
    }

    public override void SetDefaults()
    {
        // Keep the expert restriction, accessory flags, rarity and value of the original.
        Item.CloneDefaults(ItemID.LongRainbowTrailWings);
        Item.wingSlot = EquipLoader.GetEquipSlot(Mod, Name, EquipType.Wings);
        Item.width = 36;
        Item.height = 30;
    }

    public override void UpdateAccessory(Player player, bool hideVisual)
    {
        // Terraria also checks this ID for the special ascent and braking paths.
        // Do not touch player.wings; vanity, hidden equipment and dyes stay independent.
        player.wingsLogic = Starboard;
    }

    public override bool WingUpdate(Player player, bool inUse)
    {
        // Use Terraria's own active-flight flag so running at high speed never unfolds the cloth.
        player.wingFrame = inUse ? (player.TryingToHoverDown ? 3 : 2) : 0;
        return true;
    }

    public override void AddRecipes() =>
        LunarGearRecipes.Register(CreateRecipe(), bars: 10, fragments: 14);
}

// Keep the wing draw call, direction, rotation and visibility.
// Each row of the sheet is a separate 8-frame cloth cycle, drawn behind the wearer.
public sealed class DuskCloakLayer : PlayerDrawLayer
{
    public override Position GetDefaultPosition() => new AfterParent(PlayerDrawLayers.Wings);

    public override bool GetDefaultVisibility(PlayerDrawSet drawInfo) =>
        drawInfo.drawPlayer.wings == ModContent.GetInstance<DuskCloak>().Item.wingSlot;

    internal static Rectangle ClothFrame(Player player, ulong tick, bool seated)
    {
        bool airborne = player.velocity.Y != 0f || player.legFrame.Y == 5 * 56;
        bool gliding = airborne && player.controlJump && player.velocity.Y * player.gravDir > 0f;
        int row;
        if (seated)
            row = 0;
        else if (player.wingFrame is 2 or 3 && (airborne || player.controlJump))
            row = player.wingFrame;
        else if (gliding)
            row = 3;
        else
            row = Math.Abs(player.velocity.X) > 0.35f || airborne ? 1 : 0;

        int period = row switch { 0 => 10, 1 => 5, 2 => 4, _ => 6 };
        int column = (int)(tick / (ulong)period % 8);
        return new Rectangle(column * 96, row * 56, 96, 56);
    }

    // The belt is part of the visible cuirass. Its cloth and the cloak should
    // use the same lighting and dye, even when the wing slot has its own dye.
    internal static void MatchBelt(ref DrawData wing, in PlayerDrawSet drawInfo)
    {
        if (drawInfo.drawPlayer.body != ModContent.GetInstance<WarlockCuirass>().Item.bodySlot)
            return;

        wing.color = drawInfo.colorArmorBody;
        wing.shader = drawInfo.cBody;
    }

    protected override void Draw(ref PlayerDrawSet drawInfo)
    {
        Player p = drawInfo.drawPlayer;
        var atlas = TextureAssets.Wings[p.wings];
        if (!atlas.IsLoaded)
            return;

        var draws = drawInfo.DrawDataCache;
        for (int i = draws.Count - 1; i >= 0; --i) {
            DrawData wing = draws[i];
            if (wing.texture != atlas.Value)
                continue;

            int pose = p.bodyFrame.Height > 0 ? p.bodyFrame.Y / p.bodyFrame.Height : 0;
            float bob = pose is 7 or 8 or 9 or 14 or 15 or 16 ? -2f * p.gravDir : 0f;
            Vector2 center = drawInfo.Position - Main.screenPosition + p.bodyPosition
                + new Vector2(p.width / 2, p.height - 24 + bob);
            wing.position = center.Floor();
            wing.origin = new Vector2(48f, 28f);
            wing.sourceRect = ClothFrame(p, Main.GameUpdateCount, drawInfo.isSitting || drawInfo.isSleeping);
            MatchBelt(ref wing, in drawInfo);
            draws[i] = wing;
            break;
        }
    }
}

