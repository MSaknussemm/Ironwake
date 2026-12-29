using System;

namespace Ironwake.Content;

// Gameplay values in pixels and 60 Hz ticks. The meter belongs to the wielder, not each item.
internal static class RamRules
{
    public const int BaseDamage = 468;
    // Grand Dad uses separate values for item knockback and forced launch velocity.
    private const float GrandDadScale = .4f;
    public const float MaceKnockback = 77f * GrandDadScale;
    public const float RamKnockbackSpeed = 60f * GrandDadScale;
    public const int SwingTicks = 32;
    public const float ChargeDistance = 10 * 16;
    public const int Grace = 60;
    public const float HeadScale = 1f;
    public const float HeadRadius = 22f, ChargedRadius = 46f;
    public const float LightRadius = 132, PulseRadius = 18 * 16, SunderRadius = 72;
    public const float SlamRadius = 16.5f * 16;
    // Pixels per tick and pixels per tick squared. With v² = v0² + 2as,
    // a fall of 160 px from a normal start doubles weapon damage.
    public const float LaunchSpeed = 10f, Acceleration = 15f / 16f;
    public const int PulseTicks = 10, RecoveryTicks = 18;
    public const int FaultSteps = 12, StepTicks = 2, FaultHeight = 3 * 16;
    public const float FaultDamage = 1.4f;
    public const float GripToCore = 50.91169f; // offset of (36, -36) on the sprite
    public const float Windup = 0.32f;
    public const float Follow = 0.66f;

    public const int BraceTicks = 36, RushTicks = 12, RushRecovery = 10;
    public const float RushLength = 18 * 16f;
    // Keep existing wire IDs. Old charged slams and rushes use ordinary stats.
    public enum Move { Swing, Crush, Plunge, LegacyPlunge, Sunder, Ram, LegacyRam }

    // A short acceleration, a sustained drive, then a heavier brake.
    public static float RushAt(int tick)
    {
        float t = Math.Clamp(tick / (float)RushTicks, 0f, 1f);
        return RushLength * (.36f * t + .64f * Smooth(t));
    }

    public static Move Choose(bool full, bool alt, bool down) =>
        alt ? Move.Plunge :
        !full ? Move.Swing : down ? Move.Sunder : Move.Crush;

    public static bool Slam(Move mode) => mode is Move.Plunge or Move.LegacyPlunge;
    public static bool Charged(Move mode) => mode is Move.Crush or Move.Sunder;
    public static float Multiplier(Move mode) => Charged(mode) ? 2.5f : 1f;
    public static float Front(int age, float radius)
    {
        float t = Math.Clamp((age + 1) / (PulseTicks + 1f), 0f, 1f);
        return radius * (1f - (1f - t) * (1f - t));
    }

    public static float Smooth(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }

    // A small lift, a heavy accelerating arc, then a recoil instead of a second hit.
    public static float Offset(float phase)
    {
        if (phase < Windup)
            return -0.65f - 1.22f * Smooth(phase / Windup);
        // Brake just past the aim line so a level strike does not bury the head underfoot.
        if (phase < Follow) {
            float swing = Smooth((phase - Windup) / (Follow - Windup));
            return 0.16f - 2.03f * MathF.Pow(1f - swing, 1.65f);
        }
        return 0.16f - 0.62f * Smooth((phase - Follow) / (1f - Follow));
    }

    public static bool Active(float phase) => phase >= Windup && phase <= Follow;
}

internal struct RunMeter
{
    public float Distance { get; private set; }
    public bool Full => Distance >= RamRules.ChargeDistance;
    private int direction;
    private int grace;
    public float TimeLeft => grace / (float)RamRules.Grace;

    public void Clear() => this = default;

    // Count voluntary travel. Holding a direction into a wall, vertical falls and teleports do not charge.
    public bool Advance(float dx, int input)
    {
        if (!float.IsFinite(dx) || Math.Abs(dx) > 32f) {
            Clear();
            return false;
        }
        if (input == 0 || dx * input < 1f) {
            if (grace > 0 && --grace == 0)
                Clear();
            return false;
        }
        if (direction != 0 && direction != input)
            Clear();
        bool wasFull = Full;
        direction = input;
        grace = RamRules.Grace;
        Distance = Math.Min(RamRules.ChargeDistance, Distance + Math.Abs(dx));
        return Full && !wasFull;
    }
}
