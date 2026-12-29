using Terraria;
using Terraria.ID;

namespace Ironwake.Content;

// A target and the NPC owning its life must both be damageable.
internal static class AttackTargets
{
    private static bool Active(NPC n) => n != null && n.active && n.life > 0 && n.lifeMax > 0 &&
        !n.dontTakeDamage && n.takenDamageMultiplier > 0f;

    // Forced movement (rush knockback, vortex pull) stays limited to enemies.
    internal static bool Enemy(NPC n) => Active(n) && !n.friendly && !n.immortal &&
        !n.townNPC && !n.CountsAsACritter;

    // Match ordinary player projectiles even for marks acquired before Projectile.Damage.
    // Newly spawned critters are temporarily friendly. Let Terraria end that protection.
    private static bool CanStrike(Projectile attack, NPC n)
    {
        if (!Active(n) || (n.immortal && n.type != NPCID.TargetDummy)) return false;
        if (!n.friendly && !n.CountsAsACritter) return true;
        if ((uint)attack.owner >= Main.maxPlayers) return false;
        var player = Main.player[attack.owner];
        if (n.friendly)
            return (n.type == NPCID.Guide && player.killGuide) ||
                   (n.type == NPCID.Clothier && player.killClothier);
        return player.CanNPCBeHitByPlayerOrPlayerProjectile(n, attack);
    }

    // Return null from CanHitNPC for allowed hits so vanilla and other mods still get a veto.
    internal static bool TryGetHitPool(Projectile attack, NPC target, out NPC root)
    {
        root = null;
        if (!CanStrike(attack, target)) return false;
        root = Pool(target);
        return root == target || CanStrike(attack, root);
    }

    private static bool Eater(int type) => type is NPCID.EaterofWorldsHead or
        NPCID.EaterofWorldsBody or NPCID.EaterofWorldsTail;

    internal static NPC Pool(NPC n)
    {
        if (n == null) return null;
        if (n.realLife != -1) {
            if ((uint)n.realLife >= Main.maxNPCs) return null;
            var root = Main.npc[n.realLife];
            return root?.whoAmI == n.realLife ? root : null;
        }
        // The Eater can split. Follow only reciprocal links in the same chain,
        // never group independent worms simply because their type is identical.
        if (!Eater(n.type)) return n;
        for (int i = 0; i < Main.maxNPCs && n.type != NPCID.EaterofWorldsHead; i++) {
            int previous = (int)n.ai[1];
            if ((uint)previous >= Main.maxNPCs || previous == n.whoAmI) break;
            var parent = Main.npc[previous];
            if (parent == null || !parent.active || !Eater(parent.type) ||
                (int)parent.ai[0] != n.whoAmI) break;
            n = parent;
        }
        return n;
    }

    internal static bool IsBoss(NPC target, NPC root) =>
        root.boss || target.boss || Eater(root.type) ||
        NPCID.Sets.ShouldBeCountedAsBoss[root.type] || NPCID.Sets.ShouldBeCountedAsBoss[target.type];
}
