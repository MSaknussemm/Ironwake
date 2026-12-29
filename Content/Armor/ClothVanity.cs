using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Ironwake.Content.Armor;

public abstract class ClothHood : ModItem
{
    public override void SetStaticDefaults()
    {
        Item.ResearchUnlockCount = 1;
        if (Main.dedServ)
            return;

        ArmorIDs.Head.Sets.DrawHead[Item.headSlot] = false;
        ArmorIDs.Head.Sets.PreventBeardDraw[Item.headSlot] = true;
    }

    public override void SetDefaults()
    {
        Item.width = 26;
        Item.height = 26;
        Item.vanity = true;
        Item.rare = ItemRarityID.Blue;
    }
}

public abstract class ClothRobe : ModItem
{
    public override void Load()
    {
        if (!Main.dedServ)
            EquipLoader.AddEquipTexture(Mod, $"{Texture}_Legs", EquipType.Legs, this);
    }

    public override void SetStaticDefaults()
    {
        Item.ResearchUnlockCount = 1;
        if (Main.dedServ)
            return;

        ArmorIDs.Body.Sets.HidesTopSkin[Item.bodySlot] = true;
        ArmorIDs.Body.Sets.HidesBottomSkin[Item.bodySlot] = true;
    }

    public override void SetDefaults()
    {
        Item.width = 30;
        Item.height = 36;
        Item.vanity = true;
        Item.rare = ItemRarityID.Blue;
    }

    // Vanilla shares the body dye with the hem when the matched outfit is a robe.
    public override void SetMatch(bool male, ref int equipSlot, ref bool robes)
    {
        equipSlot = EquipLoader.GetEquipSlot(Mod, Name, EquipType.Legs);
        robes = true;
    }
}
