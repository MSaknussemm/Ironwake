using Terraria.ID;
using Terraria.ModLoader;

namespace Ironwake.Content.Armor;

[AutoloadEquip(EquipType.Head)]
public sealed class TealCopperHood : ClothHood
{
    public override void AddRecipes()
    {
        CreateRecipe()
            .AddIngredient<WhiteHood>()
            .AddIngredient(ItemID.TealDye)
            .AddTile(TileID.Loom)
            .Register();
    }
}

[AutoloadEquip(EquipType.Body)]
public sealed class TealRobe : ClothRobe
{
    public override void AddRecipes()
    {
        CreateRecipe()
            .AddIngredient<WhiteRobe>()
            .AddIngredient(ItemID.TealDye)
            .AddTile(TileID.Loom)
            .Register();
    }
}
