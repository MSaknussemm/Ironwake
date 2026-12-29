using System;
using Microsoft.Xna.Framework;

namespace Ironwake.Content.Warlock;

internal static partial class WarlockFx
{
    // Cache polar geometry on the two-pixel grid. Only the phase and glint change
    // while spinning, and adjacent pixels of the same material share a draw call.
    private sealed class BladeField
    {
        private const int Blades = 6;
        private readonly int width, height;
        private readonly Cell[] map;
        private readonly struct Cell
        {
            internal readonly float Phase, Radius, Width, Edge;
            internal Cell(float phase, float radius, float width, float edge)
            {
                Phase = phase;
                Radius = radius;
                Width = width;
                Edge = edge;
            }
        }

        internal BladeField(int radius, float aspect, float bore)
        {
            height = radius;
            width = Step(radius * aspect);
            map = new Cell[width * height];
            for (int y = 0; y < height; y++) {
                float dy = (2f * y + 1 - height) / height;
                for (int x = 0; x < width; x++) {
                    float dx = (2f * x + 1 - width) / width;
                    float r = MathF.Sqrt(dx * dx + dy * dy);
                    if (r < bore || r > 1) continue;
                    float f = (r - bore) / (1 - bore);
                    float sweep = 1.94f * f + .32f * MathF.Sin(MathHelper.Pi * f);
                    float phase = (MathF.Atan2(dy, dx) + sweep) * (Blades / Tau);
                    // Narrow tang, forward shoulder and a long, tapering cutting edge.
                    float shoulder = Math.Clamp((f - .09f) * 14, 0, 1);
                    float span = (.48f + .33f * shoulder) * (1 - f) + .018f;
                    float edge = Math.Clamp(2.7f / (r * radius), .032f, .19f);
                    map[y * width + x] = new Cell(phase, f, span, edge);
                }
            }
        }

        private static int Surface(in Cell cell, float spin, int age)
        {
            if (cell.Width <= 0) return 0;
            float phase = cell.Phase - spin;
            int index = (int)MathF.Floor(phase);
            float d = phase - index;
            if (d >= cell.Width) return 0;
            int blade = (index & 1) * 5;
            float glint = ((age + 9 * (index & 1)) % 26) / 26f;
            if (d < cell.Edge)
                return blade + (Math.Abs(cell.Radius - glint) < .13f ? 5 : 4);
            if (d < cell.Width * .43f) return blade + 3;
            if (d > cell.Width * .80f) return blade + 1;
            return blade + 2;
        }

        internal void Draw(Vector2 at, float spin, int age, float open, float fade, bool reverse)
        {
            int w = Step(width * open), h = Step(height * open);
            if (w < 2 || h < 2) return;
            Span<Color> tones = stackalloc Color[11] {
                Color.Transparent, Bronze, new Color(156, 61, 36), Copper, Hot, new Color(255, 227, 183),
                new Color(25, 39, 55), DeepTeal, Teal, new Color(90, 137, 154), Foam
            };
            for (int i = 1; i < tones.Length; i++) tones[i] *= fade;
            float shift = (reverse ? -spin : spin) * (Blades / Tau);
            for (int row = 0; row < h; row++) {
                int y = (reverse ? h - 1 - row : row) * height / h;
                int run = 0, last = 0;
                for (int col = 0; col <= w; col++) {
                    int tone = col == w ? 0 : Surface(in map[y * width + col * width / w], shift, age);
                    if (tone == last) continue;
                    if (last != 0)
                        Box(new Rectangle((int)at.X - w + run * 2, (int)at.Y - h + row * 2,
                            (col - run) * 2, 2), tones[last]);
                    run = col;
                    last = tone;
                }
            }
        }
    }
}
