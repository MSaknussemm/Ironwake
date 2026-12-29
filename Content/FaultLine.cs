using System;
using Microsoft.Xna.Framework;
using static Ironwake.Content.RamRules;

namespace Ironwake.Content;

// Resolve a single strip of walkable surfaces at impact. Both rendering and
// collision use these same columns, including the holes and clipped ceilings.
internal sealed class FaultLine
{
    private readonly Rectangle[] strip = new Rectangle[FaultSteps * 2 + 1];
    public const int Lifetime = FaultSteps * StepTicks + 8;

    private static bool Solid(int x, int y) => WeaponTerrain.Filled(x, y);
    private static bool Surface(int x, int y) => Solid(x, y) || WeaponTerrain.PlatformAt(x, y);

    private static Rectangle Column(int x, int y)
    {
        int height = 0;
        while (height < FaultHeight && !Solid(x, y - height - 1)) height++;
        return new Rectangle(x - 8, y - height, 16, height);
    }

    public static FaultLine Create(Vector2 impact)
    {
        // At a ledge the edge of the core can hit first. Try its two sides too.
        int mid = (int)MathF.Floor(impact.X / 16f) * 16 + 8;
        int side = impact.X < mid ? -16 : 16;
        for (int i = 0; i < 3; i++) {
            int x = mid + (i == 0 ? 0 : i == 1 ? side : -side);
            if (Math.Abs(x - impact.X) > 26) continue;
            int top = (int)impact.Y;
            // The middle of a stair may be higher than the point of contact.
            if (Solid(x, top)) {
                int limit = top - 16;
                while (top > limit && Solid(x, top - 1)) top--;
                if (Solid(x, top - 1)) continue;
            } else if (!Surface(x, top)) {
                for (int v = top - 1; v >= (top & ~15); v--)
                    if (WeaponTerrain.PlatformAt(x, v)) { top = v; break; }
            }
            for (int y = top; y <= top + 26; y++) {
                if (!Surface(x, y)) continue;
                var line = new FaultLine();
                line.strip[FaultSteps] = Column(x, y);
                line.Trace(x, y, -1);
                line.Trace(x, y, 1);
                return line;
            }
        }
        return null;
    }

    private void Trace(int x, int y, int sign)
    {
        bool gap = false;
        for (int step = 1; step <= FaultSteps; step++) {
            x += 16 * sign;
            int floor = y;
            if (Solid(x, y - 1)) {
                while (floor > y - 16 && Solid(x, floor - 1)) floor--;
                if (Solid(x, floor - 1)) break;
            } else {
                // Ascending stairs can be one tile above the last surface.
                if (!Surface(x, y)) {
                    for (int up = 1; up <= 16; up++) {
                        int v = y - up;
                        if (!WeaponTerrain.PlatformAt(x, v)) continue;
                        floor = v;
                        break;
                    }
                }
                while (floor <= y + 16 && !Surface(x, floor)) floor++;
                if (floor > y + 16) {
                    if (gap) break;
                    gap = true;
                    continue;
                }
            }
            gap = false;
            y = floor;
            strip[FaultSteps + step * sign] = Column(x, y);
        }
    }

    public bool Touches(int age, Rectangle target)
    {
        int step = age / StepTicks;
        if (step > FaultSteps) return false;
        return strip[FaultSteps - step].Intersects(target) ||
            strip[FaultSteps + step].Intersects(target);
    }

    public void Draw(int age)
    {
        for (int i = -FaultSteps; i <= FaultSteps; i++) {
            int elapsed = age - Math.Abs(i) * StepTicks;
            Rectangle cell = strip[FaultSteps + i];
            if (elapsed < 0 || elapsed >= 8 || cell.Height == 0) continue;
            MaceFx.Fissure(cell, elapsed, i);
        }
    }
}
