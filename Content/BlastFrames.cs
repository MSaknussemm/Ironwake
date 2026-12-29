using System;

namespace Ironwake.Content;

// Solid face hit by the mace. The second strip points up, away from the floor.
internal enum SolidFace : byte { None, Floor, LeftWall, Ceiling, RightWall }

internal static class BlastFrames
{
    internal const int Count = 20, Size = 160, Columns = 5;
    internal const float WaveRadius = 68f;
    internal static int Frame(int age, bool heavy) => age < 0 ? -1 : heavy ? age : age * 5 / 4;
    internal static int X(int frame) => frame % Columns * Size;
    internal static int Y(int frame, SolidFace face) =>
        (frame / Columns + (face == SolidFace.None ? 0 : Count / Columns)) * Size;
    internal static float Angle(SolidFace face) => face == SolidFace.None ? 0f : ((int)face - 1) * MathF.PI / 2f;
    internal static SolidFace Resolve(float x, float y, bool blockX, bool blockY)
    {
        bool horizontal = blockX != blockY ? blockX : Math.Abs(x) > Math.Abs(y);
        return horizontal ? (x > 0 ? SolidFace.RightWall : SolidFace.LeftWall) :
            (y > 0 ? SolidFace.Floor : SolidFace.Ceiling);
    }
}
