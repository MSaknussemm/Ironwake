using System;

namespace Ironwake.Content.Warlock;

// All timers use game ticks. Spending twice never discards partial recharge.
internal sealed class WarlockState
{
    internal const int Capacity = 6, Recharge = 20 * 60, RiftTime = 90, FlameTime = 15 * 60;
    internal const float SpeedBonus = .10f, DepletedSpeedBonus = .25f;
    internal const int RiftRadius = 6 * 16, FlameRadius = 30 * 16;
    internal const int RiftInterval = 15, RiftCut = 300, RiftCollapse = 600;
    // Age is zero-based. Damage runs after AI and before the engine decrements timeLeft.
    internal static int RiftDamage(int age) => age == RiftTime - 1 ? RiftCollapse :
        (uint)age < RiftTime && age % RiftInterval == 0 ? RiftCut : 0;
    internal const int FlameInterval = 60;
    internal static bool Pulse(int age) => (age + 1) % FlameInterval == 0;
    // Round cumulative loss, not each pulse. Ten normal hits total exactly one full life bar.
    internal static int PulseDamage(int max, int age, bool boss)
    {
        int interval = boss ? 100 : 10;
        long n = age / FlameInterval;
        return (int)(((n + 1) * max + interval / 2) / interval - (n * max + interval / 2) / interval);
    }
    internal const int ExitOpens = 12, Transfer = 20, GateTime = 39;

    // One timeline for the two portals and the actor. Only the draw scale is altered.
    internal static float BlinkScale(int tick)
    {
        float x = tick < Transfer ? (Transfer - 1 - tick) / 12f : (tick - Transfer - 1) / 10f;
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }
    internal int Charges { get; private set; } = Capacity;
    internal int Progress { get; private set; }
    internal int Burning { get; private set; }
    private int ceiling, drain, remainder;

    internal bool Spend()
    {
        if (Charges == 0) return false;
        Charges--;
        return true;
    }

    internal bool Recover()
    {
        if (Charges == Capacity || ++Progress < Recharge) return false;
        Progress = 0;
        Charges++;
        return true;
    }

    // Terraria handles movement, collision, the Solar counter and the melee damage calculation.
    internal const int Tabi = 1, Solar = 3;
    internal static int DashType(int count) => count == 0 ? Tabi : Solar;
    internal static float LaunchScale(int count) => count == 0 ? 1.5f : 1f + .05f * Math.Max(0, count - 3);
    internal static int ExtraDashDamage(int count) => count switch { 4 => 66, 5 => 124, 6 => 190, _ => 0 };

    internal static float Missing(int life, int max) =>
        Math.Clamp((max - life) / (float)Math.Max(1, max - 1), 0f, 1f);

    internal float ArmorMultiplier => Charges == Capacity ? 1.35f : 1f + .05f * Charges;

    internal float DarkFlameMultiplier(int life, int max)
    {
        if (Burning == 0) return 1f;
        float missing = Missing(life, max);
        return 1f + 9f * missing * missing;
    }

    // 盔甲充能与暗炎独立乘算。10 倍只限制暗炎，满充能且剩 1 点生命时为 1.35 × 10 = 13.5 倍。
    internal float Multiplier(int life, int max) => ArmorMultiplier * DarkFlameMultiplier(life, max);

    internal bool Ignite(int life, int max)
    {
        if (Burning > 0 || life <= 0) return false;
        // An off/on toggle must not erase a fraction of life already spent.
        // Healing between activations (including respawn) starts a fresh bar.
        if (life > ceiling) remainder = 0;
        Burning = FlameTime;
        ceiling = life;
        // Snapshot the cost. Carry the remainder so a full bar reaches zero on tick 900.
        drain = Math.Max(life, max);
        return true;
    }

    internal int ClampLife(int life) => Burning > 0 ? ceiling = Math.Min(ceiling, life) : life;

    internal int Burn(int life)
    {
        if (Burning == 0) return life;
        ClampLife(life);
        remainder += drain;
        ceiling -= remainder / FlameTime;
        remainder %= FlameTime;
        Burning--;
        return ceiling;
    }

    internal void Extinguish() => Burning = 0;

    internal void ResetBurn()
    {
        Burning = ceiling = drain = remainder = 0;
    }
}
