using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;

namespace Ironwake.Content;

// One set of tile profiles for the falling player, mace, line of sight and fissure.
// Up/Down names the solid vertical half, Left/Right the solid horizontal half.
internal static class WeaponTerrain
{
    // Match the surfaces that can arrest a descending player in TileCollision.
    // Planter boxes and placed bars are solid tops outside Sets.Platforms.
    // For multi-tile furniture only its surface row is a floor.
    private static bool Platform(Tile t)
    {
        int type = t.TileType;
        return Main.tileSolidTop[type] && (Main.tileSolid[type] || t.TileFrameY == 0);
    }

    private static bool Solid(Tile t) => Main.tileSolid[t.TileType] && !Main.tileSolidTop[t.TileType];

    private static int Top(Tile t, int x) => t.IsHalfBlock ? 8 : t.Slope switch {
        SlopeType.SlopeDownLeft => x,
        SlopeType.SlopeDownRight => 15 - x,
        _ => 0
    };

    private static int Bottom(Tile t, int x) => t.Slope switch {
        SlopeType.SlopeUpLeft => 16 - x,
        SlopeType.SlopeUpRight => x + 1,
        _ => 16
    };

    internal static bool PlatformAt(int x, int y)
    {
        if ((uint)(x >> 4) >= Main.maxTilesX || (uint)(y >> 4) >= Main.maxTilesY) return false;
        var tile = Main.tile[x >> 4, y >> 4];
        return tile.HasTile && !tile.IsActuated && Platform(tile) && Top(tile, x & 15) == (y & 15);
    }

    internal static bool Filled(int x, int y)
    {
        if ((uint)(x >> 4) >= Main.maxTilesX || (uint)(y >> 4) >= Main.maxTilesY) return false;
        var tile = Main.tile[x >> 4, y >> 4];
        return tile.HasTile && !tile.IsActuated && Solid(tile) &&
            (y & 15) >= Top(tile, x & 15) && (y & 15) < Bottom(tile, x & 15);
    }

    // Slopes are monotone within a tile. Only the two ends of the overlapped
    // pixel span can be extrema. A touch with zero overlap is a safe pose.
    internal static bool Blocked(Vector2 center, float half)
    {
        int left = (int)MathF.Floor(center.X - half);
        int right = (int)MathF.Ceiling(center.X + half) - 1;
        float top = center.Y - half, bottom = center.Y + half;
        int y1 = Math.Max(0, (int)MathF.Floor(top / 16f));
        int y2 = Math.Min(Main.maxTilesY - 1, (int)MathF.Ceiling(bottom / 16f) - 1);
        for (int y = y1; y <= y2; y++) {
            for (int x = Math.Max(0, left >> 4); x <= (right >> 4) && x < Main.maxTilesX; x++) {
                var t = Main.tile[x, y];
                if (!t.HasTile || t.IsActuated || !Solid(t)) continue;
                int a = Math.Max(0, left - x * 16), b = Math.Min(15, right - x * 16);
                if (bottom > y * 16 + Math.Min(Top(t, a), Top(t, b)) &&
                    top < y * 16 + Math.Max(Bottom(t, a), Bottom(t, b))) return true;
            }
        }
        return false;
    }

    // Sweep the player's entire rectangle. Each full/half block contributes
    // one rectangle and a stair-shaped solid contributes 16 pixel columns.
    // Open intervals let a dash slide flush along a floor or ceiling.
    private static bool ClipAxis(float start, float move, float lower, float upper, ref float enter, ref float exit)
    {
        if (Math.Abs(move) < 1e-6f) return start > lower && start < upper;
        float a = (lower - start) / move, b = (upper - start) / move;
        enter = Math.Max(enter, Math.Min(a, b));
        exit = Math.Min(exit, Math.Max(a, b));
        return enter < exit;
    }

    internal static float ClearFraction(Vector2 at, Vector2 travel, int width, int height)
    {
        Vector2 end = at + travel;
        int x1 = Math.Max(0, (int)MathF.Floor(Math.Min(at.X, end.X) / 16));
        int x2 = Math.Min(Main.maxTilesX - 1, (int)MathF.Floor((Math.Max(at.X, end.X) + width) / 16));
        int y1 = Math.Max(0, (int)MathF.Floor(Math.Min(at.Y, end.Y) / 16));
        int y2 = Math.Min(Main.maxTilesY - 1, (int)MathF.Floor((Math.Max(at.Y, end.Y) + height) / 16));
        float limit = 1f;
        for (int y = y1; y <= y2; y++) {
            for (int x = x1; x <= x2; x++) {
                var t = Main.tile[x, y];
                if (!t.HasTile || t.IsActuated || !Solid(t)) continue;
                int span = t.Slope == SlopeType.Solid ? 16 : 1;
                for (int i = 0; i < 16; i += span) {
                    int left = 16 * x + i;
                    float enter = 0, exit = limit;
                    if (!ClipAxis(at.X, travel.X, left - width, left + span, ref enter, ref exit) ||
                        !ClipAxis(at.Y, travel.Y, 16 * y + Top(t, i) - height, 16 * y + Bottom(t, i), ref enter, ref exit)) continue;
                    if (enter <= 0f) return 0f;
                    limit = enter;
                }
            }
        }
        return limit;
    }

    // Sweep the round, spiked head against the top of a one-way surface.
    // For the face, solve for the instant the lowest point touches it. Past
    // either end of the face the first contact is with that endpoint instead.
    internal static bool SwingSurface(Vector2 from, Vector2 to, float radius,
        out Vector2 point, out Vector2 center)
    {
        point = default;
        center = to;
        Vector2 motion = to - from;
        // StrikeTerrain filters discontinuous poses before calling this sweep.
        if (motion.Y <= 0) return false;
        float speed2 = motion.LengthSquared();
        float best = float.MaxValue, closest = float.MaxValue;
        int left = Math.Max(0, (int)MathF.Floor((Math.Min(from.X, to.X) - radius) / 16));
        int right = Math.Min(Main.maxTilesX - 1, (int)MathF.Floor((Math.Max(from.X, to.X) + radius) / 16));
        int top = Math.Max(0, (int)MathF.Floor(from.Y / 16));
        int bottom = Math.Min(Main.maxTilesY - 1, (int)MathF.Floor((to.Y + radius) / 16));
        for (int row = top; row <= bottom; row++) {
            for (int col = left; col <= right; col++) {
                Tile tile = Main.tile[col, row];
                if (!tile.HasTile || tile.IsActuated || !Platform(tile)) continue;
                int span = tile.Slope == SlopeType.Solid ? 16 : 1;
                for (int i = 0; i < 16; i += span) {
                    float y = row * 16 + Top(tile, i);
                    if (y < from.Y || y > to.Y + radius) continue;
                    float t = Math.Max(0, (y - radius - from.Y) / motion.Y);
                    if (t > best || t > 1) continue;
                    int x0 = col * 16 + i;
                    float x = from.X + motion.X * t;
                    float edge = Math.Clamp(x, x0, x0 + span);
                    if (x != edge) {
                        Vector2 rel = from - new Vector2(edge, y);
                        float c = rel.LengthSquared() - radius * radius;
                        if (c > 0) {
                            float b = Vector2.Dot(rel, motion);
                            float discriminant = b * b - speed2 * c;
                            if (b >= 0 || discriminant < 0) continue;
                            t = c / (-b + MathF.Sqrt(discriminant));
                            if (t > 1 || t > best || from.Y + motion.Y * t > y) continue;
                        }
                    }
                    Vector2 at = from + motion * t;
                    float offset = Math.Abs(at.X - edge);
                    if (t == best && offset >= closest) continue;
                    best = t;
                    closest = offset;
                    point = new Vector2(edge, y);
                    center = at;
                }
            }
        }
        return best <= 1;
    }

    // Sweep a leading horizontal edge over every crossed tile row, including
    // the final partial tick. No speed-dependent cutoff or endpoint-only test.
    internal static bool Cross(Vector2 from, Vector2 to, float half, int gravity,
        out Vector2 point)
    {
        point = default;
        float dy = to.Y - from.Y;
        if (dy * gravity <= 0 || Math.Abs(to.X - from.X) > 96f) return false;
        int first = Math.Max(0, (int)MathF.Floor((Math.Min(from.Y, to.Y) - .01f) / 16));
        int last = Math.Min(Main.maxTilesY - 1, (int)MathF.Floor((Math.Max(from.Y, to.Y) + .01f) / 16));
        int left = Math.Max(0, (int)MathF.Floor((Math.Min(from.X, to.X) - half) / 16));
        int right = Math.Min(Main.maxTilesX - 1, (int)MathF.Floor((Math.Max(from.X, to.X) + half) / 16));
        float best = float.MaxValue, nearest = float.MaxValue;
        int row = gravity > 0 ? first : last;
        for (; row >= first && row <= last; row += gravity) {
            for (int col = left; col <= right; col++) {
                Tile t = Main.tile[col, row];
                if (!t.HasTile || t.IsActuated) continue;
                if (Platform(t) ? gravity < 0 : !Solid(t)) continue;
                int span = t.Slope == SlopeType.Solid ? 16 : 1;
                for (int i = 0; i < 16; i += span) {
                    int y = row * 16 + (gravity > 0 ? Top(t, i) : Bottom(t, i));
                    float travel = (y - from.Y) * gravity;
                    if (travel < -.01f || travel > Math.Abs(dy) + .01f || travel > best) continue;
                    float x = MathHelper.Lerp(from.X, to.X, Math.Clamp((y - from.Y) / dy, 0f, 1f));
                    int start = col * 16 + i;
                    float contact = Math.Clamp(x, start, start + span);
                    float distance = Math.Abs(x - contact);
                    if (distance >= half - .001f || (travel == best && distance >= nearest)) continue;
                    best = travel;
                    nearest = distance;
                    point = new Vector2(contact, y);
                }
            }
            if (best < float.MaxValue) return true;
        }
        return false;
    }
}
