using Terraria.ID;
using Terraria.ModLoader;

namespace Ironwake.Content.Armor;

[AutoloadEquip(EquipType.Head)]
public sealed class WhiteHood : ClothHood
{
    public override void AddRecipes()
    {
        CreateRecipe()
            .AddIngredient(ItemID.Silk, 5)
            .AddTile(TileID.Loom)
            .Register();
    }
}

[AutoloadEquip(EquipType.Body)]
public sealed class WhiteRobe : ClothRobe
{
    public override void AddRecipes()
    {
        CreateRecipe()
            .AddIngredient(ItemID.Silk, 15)
            .AddTile(TileID.Loom)
            .Register();
    }
}
