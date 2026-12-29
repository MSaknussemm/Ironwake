using Terraria;
using Terraria.ID;
using Terraria.GameInput;
using Terraria.GameContent.UI.Chat;
using Terraria.Localization;
using Terraria.ModLoader;
using System;
using Mono.Cecil.Cil;
using MonoMod.Cil;

namespace Ironwake.Content.Warlock;

public sealed class WarlockKeys : ModSystem
{
    internal static ModKeybind Blink, Rift, Flame;

    public override void Load()
    {
        Blink = KeybindLoader.RegisterKeybind(Mod, "WarlockBlink", "V");
        Rift = KeybindLoader.RegisterKeybind(Mod, "WarlockRift", "X");
        Flame = KeybindLoader.RegisterKeybind(Mod, "WarlockFlame", "G");
        On_Player.Heal += Heal;
        On_Player.HealEffect += HealEffect;
        On_Player.DashMovement += WarlockPlayer.DashMovement;
        IL_Player.DashMovement += FilterDashParticles;
    }

    public override void Unload()
    {
        On_Player.Heal -= Heal;
        On_Player.HealEffect -= HealEffect;
        On_Player.DashMovement -= WarlockPlayer.DashMovement;
        IL_Player.DashMovement -= FilterDashParticles;
        Blink = Rift = Flame = null;
    }

    // Affect only particles emitted directly by vanilla dash movement. Dust from
    // simultaneous weapons, burning debuffs, and impacts is outside this method.
    private static void FilterDashParticles(ILContext il)
    {
        var cursor = new ILCursor(il);
        while (cursor.TryGotoNext(MoveType.After, i => i.MatchCall<Dust>(nameof(Dust.NewDust)))) {
            cursor.Emit(OpCodes.Ldarg_0);
            cursor.EmitDelegate<Func<int, Player, int>>(FilterDust);
        }
        cursor.Index = 0;
        while (cursor.TryGotoNext(MoveType.After, i => i.MatchCall<Gore>(nameof(Gore.NewGore)))) {
            cursor.Emit(OpCodes.Ldarg_0);
            cursor.EmitDelegate<Func<int, Player, int>>(FilterSmoke);
        }
    }

    private static bool CustomTrail(Player player) =>
        player.dash is WarlockState.Solar or WarlockState.Tabi &&
        player.TryGetModPlayer<WarlockPlayer>(out var user) && user.Equipped &&
        (user.Dashing || player.dash == player.dashType);

    // Preserve the engine's return slot for the remaining velocity and shader writes.
    private static int FilterDust(int slot, Player player)
    {
        if ((uint)slot < Main.maxDust && CustomTrail(player) &&
            Main.dust[slot].type is DustID.Torch or DustID.Smoke)
            Main.dust[slot].active = false;
        return slot;
    }

    private static int FilterSmoke(int slot, Player player)
    {
        if ((uint)slot < Main.maxGore && CustomTrail(player) &&
            Main.gore[slot].type is >= 61 and <= 63)
            Main.gore[slot].active = false;
        return slot;
    }

    private static void Heal(On_Player.orig_Heal orig, Player p, int amount)
    {
        if (amount > 0 && p.TryGetModPlayer<WarlockPlayer>(out var w) && w.Burning) return;
        orig(p, amount);
    }

    private static void HealEffect(On_Player.orig_HealEffect orig, Player p, int amount, bool broadcast)
    {
        // Some projectiles write statLife directly before displaying their heal.
        if (amount > 0 && p.TryGetModPlayer<WarlockPlayer>(out var w) && w.Burning) {
            w.LockLife();
            return;
        }
        orig(p, amount, broadcast);
    }

    internal static string Label(ModKeybind binding)
    {
        if (Main.dedServ) return "";
        bool gamepad = PlayerInput.UsingGamepad;
        var keys = binding.GetAssignedKeys(gamepad ? InputMode.XBoxGamepad : InputMode.Keyboard);
        if (keys.Count == 0) return "[" + Language.GetTextValue("Mods.Ironwake.Warlock.Unbound") + "]";
        if (!gamepad) return "[" + string.Join("/", keys) + "]";
        // Gamepad icons are already bracketed chat tags. Keep the binding list intact.
        return string.Join("/", keys.ConvertAll(GlyphTagHandler.GenerateTag));
    }

    // Includes life written by hearts, life-steal projectiles and external healing after Player.Update.
    public override void PostUpdateEverything()
    {
        if (Main.dedServ || Main.gameMenu) return;
        Player p = Main.LocalPlayer;
        if (p.active && !p.dead) p.GetModPlayer<WarlockPlayer>().EndFrame();
    }
}

// Keep the combat item IDs stable. Each piece now registers its own equip texture.
public abstract class WarlockPiece : ModItem
{
    public override void SetStaticDefaults() => Item.ResearchUnlockCount = 1;

    public override void SetDefaults()
    {
        Item.rare = ItemRarityID.Red;
        Item.value = Item.sellPrice(gold: 10);
        Item.width = 30;
        Item.height = 26;
    }
}

// Each pillar contributes the full fragment cost of the matching vanilla piece.
internal static class LunarGearRecipes
{
    internal static void Register(Recipe recipe, int bars, int fragments) =>
        recipe.AddIngredient(ItemID.FragmentSolar, fragments)
            .AddIngredient(ItemID.FragmentVortex, fragments)
            .AddIngredient(ItemID.FragmentNebula, fragments)
            .AddIngredient(ItemID.FragmentStardust, fragments)
            .AddIngredient(ItemID.LunarBar, bars)
            .AddTile(TileID.LunarCraftingStation)
            .Register();
}

[AutoloadEquip(EquipType.Head)]
public sealed class WarlockFaceguard : WarlockHeadpiece
{
    public override string Texture => "Ironwake/Content/Armor/TealCopperFaceguard";
}

public abstract class WarlockHeadpiece : WarlockPiece
{
    public override void AddRecipes() =>
        LunarGearRecipes.Register(CreateRecipe(), bars: 8, fragments: 10);

    public override void SetStaticDefaults()
    {
        base.SetStaticDefaults();
        if (Main.dedServ)
            return;

        ArmorIDs.Head.Sets.DrawFullHair[Item.headSlot] = true;
        ArmorIDs.Head.Sets.DrawsBackHairWithoutHeadgear[Item.headSlot] = true;
    }

    public override void SetDefaults()
    {
        base.SetDefaults();
        Item.defense = 14;
    }

    public override bool IsArmorSet(Item head, Item body, Item legs) =>
        head.type == Type && body.type == ModContent.ItemType<WarlockCuirass>() &&
        legs.type == ModContent.ItemType<WarlockGreaves>();

    public override void UpdateArmorSet(Player player)
    {
        var warlock = player.GetModPlayer<WarlockPlayer>();
        warlock.Equipped = true;
        player.moveSpeed += WarlockState.SpeedBonus;
        player.manaCost -= .25f;
        player.maxMinions += 3;

        if (player.whoAmI == Main.myPlayer && !Main.dedServ)
            player.setBonus = Language.GetTextValue("Mods.Ironwake.Warlock.SetBonus",
                warlock.State.Charges, WarlockKeys.Label(WarlockKeys.Blink),
                WarlockKeys.Label(WarlockKeys.Rift), WarlockKeys.Label(WarlockKeys.Flame),
                WarlockState.FlameRadius / 16, WarlockState.Recharge / 60);
    }
}

[AutoloadEquip(EquipType.Body)]
public sealed class WarlockCuirass : WarlockPiece
{
    public override string Texture => "Ironwake/Content/Armor/TealCopperCuirass";
    public override void AddRecipes() =>
        LunarGearRecipes.Register(CreateRecipe(), bars: 16, fragments: 20);

    public override void SetStaticDefaults()
    {
        base.SetStaticDefaults();
        if (Main.dedServ)
            return;

        // The robe and gloves cover the complete arm, including raised and extended poses.
        ArmorIDs.Body.Sets.HidesTopSkin[Item.bodySlot] = true;
        ArmorIDs.Body.Sets.HidesArms[Item.bodySlot] = true;
        ArmorIDs.Body.Sets.HidesHands[Item.bodySlot] = true;
    }

    public override void SetDefaults()
    {
        base.SetDefaults();
        Item.defense = 24;
    }
}

[AutoloadEquip(EquipType.Legs)]
public sealed class WarlockGreaves : WarlockPiece
{
    public override string Texture => "Ironwake/Content/Armor/TealCopperGreaves";
    public override void AddRecipes() =>
        LunarGearRecipes.Register(CreateRecipe(), bars: 12, fragments: 15);

    public override void SetStaticDefaults()
    {
        base.SetStaticDefaults();
        if (!Main.dedServ)
            ArmorIDs.Legs.Sets.HidesBottomSkin[Item.legSlot] = true;
    }

    public override void SetDefaults()
    {
        base.SetDefaults();
        Item.defense = 16;
    }
}
