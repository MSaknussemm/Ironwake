using System;
using Microsoft.Xna.Framework;

namespace Ironwake.Content;

internal static class MaceGeometry
{
    // Terraria's MagicPixel is 1 x 1000 here. Source rectangles are in texels, not world pixels.
    internal static readonly Rectangle Pixel = new(0, 0, 1, 1);
    internal static bool Continuous(Vector2 from, Vector2 to) =>
        Vector2.DistanceSquared(from, to) <= 96f * 96f;

    public static bool Disc(Vector2 center, float radius, Rectangle target)
    {
        float x = center.X - Math.Clamp(center.X, target.Left, target.Right);
        float y = center.Y - Math.Clamp(center.Y, target.Top, target.Bottom);
        return x * x + y * y <= radius * radius;
    }

    // Capsule vs axis-aligned box, without extending the hit zone back along the haft.
    public static bool Sweep(Vector2 from, Vector2 to, float radius, Rectangle target)
    {
        if (Disc(from, radius, target) || Disc(to, radius, target))
            return true;
        Vector2 v = to - from;
        float lengthSquared = v.LengthSquared();
        if (lengthSquared < 1e-5f)
            return false;
        if (Math.Max(from.X, to.X) + radius < target.Left || Math.Min(from.X, to.X) - radius > target.Right ||
            Math.Max(from.Y, to.Y) + radius < target.Top || Math.Min(from.Y, to.Y) - radius > target.Bottom)
            return false;
        // Test the central segment against the unexpanded box, then the four rounded corners.
        float lo = 0, hi = 1;
        if (Clip(from.X, v.X, target.Left, target.Right, ref lo, ref hi) &&
            Clip(from.Y, v.Y, target.Top, target.Bottom, ref lo, ref hi))
            return true;
        for (int i = 0; i < 4; i++) {
            Vector2 corner = new((i & 1) == 0 ? target.Left : target.Right, i < 2 ? target.Top : target.Bottom);
            float t = Math.Clamp(Vector2.Dot(corner - from, v) / lengthSquared, 0f, 1f);
            if (Vector2.DistanceSquared(corner, from + v * t) <= radius * radius)
                return true;
        }
        return false;
    }

    private static bool Clip(float origin, float delta, int min, int max, ref float lo, ref float hi)
    {
        if (Math.Abs(delta) < 1e-6f)
            return origin >= min && origin <= max;
        float a = (min - origin) / delta;
        float b = (max - origin) / delta;
        lo = Math.Max(lo, Math.Min(a, b));
        hi = Math.Min(hi, Math.Max(a, b));
        return lo <= hi;
    }
}
