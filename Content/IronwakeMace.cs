using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using static Ironwake.Content.RamRules;

namespace Ironwake.Content;

public sealed class IronwakeMace : ModItem
{
    public override void SetStaticDefaults() => Item.ResearchUnlockCount = 1;

    public override void SetDefaults()
    {
        Item.damage = BaseDamage;
        Item.DamageType = DamageClass.Melee;
        Item.width = 74;
        Item.height = 74;
        Item.knockBack = MaceKnockback;
        Item.useStyle = ItemUseStyleID.Shoot;
        Item.useTime = Item.useAnimation = SwingTicks;
        Item.noUseGraphic = true;
        Item.noMelee = true;
        Item.autoReuse = true;
        Item.shoot = ModContent.ProjectileType<MaceMotion>();
        Item.shootSpeed = 1f;
        Item.rare = ItemRarityID.Yellow;
        Item.value = Item.sellPrice(gold: 10);
    }

    public override bool AltFunctionUse(Player player) => true;

    public override bool CanUseItem(Player player) =>
        player.ownedProjectileCounts[Item.shoot] == 0 &&
        (player.altFunctionUse != 2 || RamPlayer.CanSlam(player));

    public override bool Shoot(Player player, EntitySource_ItemUse_WithAmmo source, Vector2 position,
        Vector2 velocity, int type, int damage, float knockback)
    {
        if (Main.myPlayer != player.whoAmI)
            return false;
        var rider = player.GetModPlayer<RamPlayer>();
        Move move = Choose(rider.Meter.Full, player.altFunctionUse == 2, player.controlDown);
        Vector2 aim = velocity.SafeNormalize(Vector2.UnitX * player.direction);
        if (Slam(move))
            aim = Vector2.UnitX * (aim.X == 0 ? player.direction : System.Math.Sign(aim.X));
        else if (move == Move.Sunder)
            aim = Vector2.Normalize(new Vector2(aim.X == 0 ? player.direction : System.Math.Sign(aim.X),
                .86f * player.gravDir));
        int period = System.Math.Clamp(player.itemAnimationMax, 14, 120);
        // A left press can still become a rush. Spend the charge only on a short release.
        Projectile.NewProjectile(source, player.MountedCenter, aim, type, damage, knockback,
            player.whoAmI, (float)move, 0, period);
        return false;
    }

    public override void AddRecipes() => CreateRecipe()
        .AddIngredient(ItemID.Mace)
        .AddIngredient(ItemID.Chain, 10)
        .AddIngredient(ItemID.SoulofNight, 8)
        .AddIngredient(ItemID.BeetleHusk, 6)
        .AddTile(TileID.HeavyWorkBench)
        .Register();
}
