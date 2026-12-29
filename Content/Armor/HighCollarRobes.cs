using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Ironwake.Content.Armor;

public abstract class HighCollarRobe : ClothRobe
{
    public override void SetStaticDefaults()
    {
        base.SetStaticDefaults();
        if (Main.dedServ)
            return;

        // The short collar is on the shoulder layer. Keep it visible with raised arms.
        ArmorIDs.Body.Sets.showsShouldersWhileJumping[Item.bodySlot] = true;
        ArmorIDs.Body.Sets.HidesArms[Item.bodySlot] = true;
        ArmorIDs.Body.Sets.HidesHands[Item.bodySlot] = true;
    }
}

[AutoloadEquip(EquipType.Body)]
public sealed class WhiteHighCollarRobe : HighCollarRobe
{
    public override void AddRecipes()
    {
        CreateRecipe()
            .AddIngredient<WhiteRobe>()
            .AddIngredient(ItemID.Silk, 5)
            .AddTile(TileID.Loom)
            .Register();
    }
}

[AutoloadEquip(EquipType.Body)]
public sealed class TealHighCollarRobe : HighCollarRobe
{
    public override void AddRecipes()
    {
        CreateRecipe()
            .AddIngredient<TealRobe>()
            .AddIngredient(ItemID.Silk, 5)
            .AddTile(TileID.Loom)
            .Register();

        CreateRecipe()
            .AddIngredient<WhiteHighCollarRobe>()
            .AddIngredient(ItemID.TealDye)
            .AddTile(TileID.Loom)
            .Register();
    }
}
