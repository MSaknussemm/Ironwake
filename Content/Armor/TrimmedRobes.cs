using Terraria.ID;
using Terraria.ModLoader;

namespace Ironwake.Content.Armor;

[AutoloadEquip(EquipType.Body)]
public sealed class WhiteTrimmedRobe : HighCollarRobe
{
    public override void AddRecipes()
    {
        CreateRecipe()
            .AddIngredient<WhiteRobe>()
            .AddIngredient(ItemID.Silk, 3)
            .AddTile(TileID.Loom)
            .Register();
    }
}

[AutoloadEquip(EquipType.Body)]
public sealed class TealTrimmedRobe : HighCollarRobe
{
    public override void AddRecipes()
    {
        CreateRecipe()
            .AddIngredient<TealRobe>()
            .AddIngredient(ItemID.Silk, 3)
            .AddTile(TileID.Loom)
            .Register();

        CreateRecipe()
            .AddIngredient<WhiteTrimmedRobe>()
            .AddIngredient(ItemID.TealDye)
            .AddTile(TileID.Loom)
            .Register();
    }
}
