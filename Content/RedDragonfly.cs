using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using static Ironwake.Content.AttackTargets;

namespace Ironwake.Content;

public sealed class RedDragonfly : ModItem
{
    internal const int SpearDamage = 54, SpiritDamage = SpearDamage;

    public override void SetStaticDefaults()
    {
        Item.ResearchUnlockCount = 1;
        ItemID.Sets.Spears[Type] = true;
    }

    public override void SetDefaults()
    {
        Item.damage = SpearDamage;
        Item.DamageType = DamageClass.Melee;
        Item.width = Item.height = 60;
        Item.useStyle = ItemUseStyleID.Shoot;
        Item.useTime = Item.useAnimation = 16;
        Item.noUseGraphic = Item.noMelee = true;
        Item.autoReuse = true;
        Item.rare = ItemRarityID.Expert;
        Item.shoot = ModContent.ProjectileType<DragonflySpear>();
        Item.shootSpeed = 1f;
    }

    public override bool AltFunctionUse(Player player) => true;
    public override bool CanUseItem(Player player) => player.ownedProjectileCounts[Item.shoot] == 0;

    public override bool Shoot(Player player, EntitySource_ItemUse_WithAmmo source, Vector2 position,
        Vector2 velocity, int type, int damage, float knockback)
    {
        if (Main.myPlayer == player.whoAmI) {
            var aim = velocity.SafeNormalize(player.direction * Vector2.UnitX);
            var chain = player.GetModPlayer<DragonflyGuard>();
            bool right = player.altFunctionUse == 2;
            int move = chain.NextAttack(right);
            Projectile.NewProjectile(source, player.MountedCenter, aim, type, damage, 6f,
                player.whoAmI, move, 0, Math.Clamp(player.itemAnimationMax, 9, 60));
        }
        return false;
    }

    public override void AddRecipes()
    {
        // Keep the base recipe when WS is installed. Its legacy spear may
        // replace the insect, but cannot bypass the Hardmode materials.
        void RegisterWith(int dragonfly) => CreateRecipe()
            .AddIngredient(ItemID.MushroomSpear)
            .AddIngredient(dragonfly)
            .AddIngredient(ItemID.SoulofNight, 5)
            .AddIngredient(ItemID.SoulofLight, 5)
            .AddTile(TileID.WorkBenches)
            .Register();

        RegisterWith(ItemID.RedDragonfly);
        if (ModContent.TryFind<ModItem>("THEWSsMOD/M1", out var old))
            RegisterWith(old.Type);
    }
}

public abstract class DragonflyAttack : ModProjectile
{
    protected void Setup(int width, int height)
    {
        Projectile.width = width;
        Projectile.height = height;
        Projectile.DamageType = DamageClass.Melee;
        Projectile.friendly = true;
        Projectile.penetrate = -1;
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = -1;
    }

    // A health pool can be represented by many hittable pieces. Always validate
    // the piece as well as its owner, including at the delayed cut's impact tick.
    protected HashSet<NPC> struck = new();

    public override bool? CanHitNPC(NPC target)
    {
        return TryGetHitPool(Projectile, target, out var root) && !struck.Contains(root) ? null : false;
    }

    public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
    {
        if (damageDone > 0) struck.Add(Pool(target));
    }

    public override bool CanHitPvp(Player target) => false;
}

// Use the engine's post-defense stage so armor, damage caps and other mods can
// still reduce the hit. Never issue a second StrikeNPC for the white number.
public abstract class DragonflyRatio : DragonflyAttack
{
    protected abstract int NormalDivisor { get; }
    protected abstract int BossDivisor { get; }
    private int ordinary;
    private bool showSplit;

    public override void ModifyHitNPC(NPC target, ref NPC.HitModifiers modifiers)
    {
        showSplit = false;
        if (!TryGetHitPool(Projectile, target, out var root)) return;
        bool light = this is DragonflyLight;
        int divisor = IsBoss(target, root) ? BossDivisor : NormalDivisor;
        int amount = Math.Max(1, root.lifeMax / divisor);
        modifiers.DisableCrit();
        modifiers.DamageVariationScale *= 0f;
        // The luminous extension carries a one-damage projectile only to trigger
        // vanilla collision. Normalize it to the one-point defense floor.
        if (light) modifiers.SourceDamage *= 0f;
        ordinary = light ? 0 : modifiers.GetDamage(Projectile.damage, false);
        modifiers.FinalDamage.Base += amount - (light ? 1 : 0);
        modifiers.ModifyHitInfo += (ref NPC.HitInfo hit) => {
            if (hit.InstantKill || hit.HideCombatText || hit.Damage <= ordinary) return;
            hit.HideCombatText = true;
            showSplit = true;
        };
    }

    public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
    {
        base.OnHitNPC(target, hit, damageDone);
        if (!showSplit || Main.dedServ || damageDone <= 0) return;
        int white = hit.Damage - ordinary;
        if (ordinary > 0)
            CombatText.NewText(target.Hitbox, CombatText.DamagedHostile, ordinary);
        if (white <= 0) return;
        var label = target.Hitbox;
        label.Y -= this is DragonflyLight ? 42 : 20;
        CombatText.NewText(label, Color.White, white);
    }
}

// A second hitbox allows steel and the luminous tip to resolve independently
// even if they touch the same NPC on adjacent ticks. The holdout owns its pose.
public sealed class DragonflyLight : DragonflyRatio
{
    public override string Texture => "Ironwake/Content/DragonflySpear";
    // ai[0] belongs to this light, independently of the phantom flock.
    private bool Rush => Projectile.ai[0] == 1f;
    protected override int NormalDivisor => Rush ? 10 : 20;
    protected override int BossDivisor => Rush ? 100 : 200;
    private float radius, bridgeRadius;
    private bool pulse, wasLit, bridge;
    private Vector2 start, end, previousEnd, lastGrip;
    internal bool Current(int owner) => Projectile.active && Projectile.owner == owner &&
        (uint)Projectile.whoAmI < Main.maxProjectiles && Main.projectile[Projectile.whoAmI] == Projectile &&
        Projectile.ModProjectile == this;

    // The spear retains the hit ledger even if this short-lived helper gets replaced.
    internal void Bind(HashSet<NPC> hitPools) => struck = hitPools;

    public override void SetDefaults()
    {
        Setup(4, 4);
        Projectile.ownerHitCheck = true;
        Projectile.hide = true;
        Projectile.ignoreWater = true;
        Projectile.tileCollide = false;
        Projectile.timeLeft = 3;
    }

    public override bool ShouldUpdatePosition() => false;
    public override bool? CanCutTiles() => false;
    public override bool PreDraw(ref Color lightColor) => false;
    public override bool? CanDamage() => pulse ? null : false;
    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox) =>
        MaceGeometry.Sweep(start, end, radius, targetHitbox) ||
        (bridge && MaceGeometry.Sweep(previousEnd, start, bridgeRadius, targetHitbox));

    internal void Strike(Vector2 grip, Vector2 tip, Vector2 axis, float distance)
    {
        Projectile.timeLeft = 3;
        Projectile.Center = tip + axis * (distance * .5f);
        if (distance <= .25f || Main.myPlayer != Projectile.owner) {
            wasLit = false;
            return;
        }
        previousEnd = end;
        float lastRadius = radius;
        radius = Math.Min(3f, distance * .5f);
        bridgeRadius = Math.Min(lastRadius, radius);
        start = tip + axis * radius;
        end = tip + axis * (distance - radius);
        // On a quick outward jab the tip can travel farther than the glow's
        // whole length in one tick. ownerHitCheck covers the swept gap too.
        bridge = wasLit && MaceGeometry.Continuous(lastGrip, grip) &&
            Vector2.Dot(start - previousEnd, axis) > 0 &&
            Vector2.DistanceSquared(previousEnd, start) < 220f * 220f;
        lastGrip = grip;
        wasLit = true;
        pulse = true;
        try { Projectile.Damage(); }
        finally { pulse = false; }
    }
}
