using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace Ironwake.Content;

internal static class DragonflyFx
{
    internal const float PoleLength = 12 * 16, MaxLight = 3 * 16;
    private static readonly Color Red = new(232, 43, 57);
    private static readonly Color Coral = new(255, 133, 109);
    private static readonly Color Silver = new(216, 240, 255);
    private static readonly SoundStyle Slice = new("Ironwake/Content/SteelCut") {
        PitchVariance = .05f, Volume = .68f, MaxInstances = 3
    };

    internal static void CutSound(Vector2 origin) => SoundEngine.PlaySound(Slice, origin);

    // One in-world pixel cell is two texels. A diagonal chain of cells with
    // dark neighbours on both sides gives the spear a stepped silhouette at
    // every angle. All rows stay attached to the tip as the player thrusts.
    private const int PoleCells = 68;
    private const int PoleSize = PoleCells * 2;
    private const float PoleScale = PoleLength / (PoleSize * 1.41421356f);
    private static Texture2D shaftTexture;

    private static Color[] BuildShaft()
    {
        var pixels = new Color[PoleSize * PoleSize];
        void Cell(int x, int y, Color color)
        {
            int k = (2 * y * PoleSize) + 2 * x;
            pixels[k] = pixels[k + 1] = pixels[k + PoleSize] = pixels[k + PoleSize + 1] = color;
        }

        var ink = new Color(30, 19, 33);
        var plum = new Color(57, 25, 42);
        var steel = new Color(128, 130, 151);
        var silver = new Color(206, 213, 224);
        var iron = new Color(63, 60, 77);
        var red = new Color(193, 53, 49);
        var vermilion = new Color(234, 83, 63);
        var copper = new Color(243, 152, 106);
        var worn = new Color(138, 45, 47);

        for (int i = 13; i < PoleCells; i++) {
            // The bright cells meet corner to corner. Only the socket and
            // the steel foot get an extra pair of outline pixels.
            Color ridge = i switch {
                14 or 17 or 63 or 67 => iron,
                15 or 65 => silver,
                16 or 34 or 53 or 64 or 66 => steel,
                20 or 26 or 40 or 57 => copper,
                18 or 19 or 21 or 27 or 28 or 37 or 38 or 39 or 49 or 56 or 58 or 59 => vermilion,
                24 or 32 or 35 or 44 or 45 or 51 or 54 or 61 or 62 => worn,
                _ => red
            };
            Cell(i, i, ridge);
            Cell(i, i - 1, ink);
            Cell(i - 1, i, i is 15 or 16 or 64 or 65 ? iron : i % 5 == 0 ? ink : plum);
            if (i is 15 or 16 or 65 or 66) {
                Cell(i, i - 2, ink);
                Cell(i - 2, i, ink);
            }
        }
        return pixels;
    }

    // Created lazily on the render thread. The whole pole takes one draw.
    private static Texture2D ShaftTexture()
    {
        if (shaftTexture is { IsDisposed: false }) return shaftTexture;
        var texture = new Texture2D(Main.instance.GraphicsDevice, PoleSize, PoleSize);
        texture.SetData(BuildShaft());
        return shaftTexture = texture;
    }

    internal static void Unload()
    {
        var old = shaftTexture;
        shaftTexture = null;
        if (old != null) Main.QueueMainThreadAction(old.Dispose);
    }

    // All paths are in world coordinates. Restrict MagicPixel to one texel.
    private static void Stroke(Vector2 a, Vector2 b, float width, Color color)
    {
        Vector2 v = b - a;
        float length = v.Length();
        if (!(length > .1f && length < 190f) || width <= 0) return;
        Main.EntitySpriteDraw(TextureAssets.MagicPixel.Value, a - Main.screenPosition,
            MaceGeometry.Pixel, color, v.ToRotation(), new Vector2(0, .5f),
            new Vector2(length + .35f, width), SpriteEffects.None);
    }

    private static void Glint(Vector2 pt, Vector2 aim, float strength)
    {
        if (strength <= 0) return;
        Vector2 u = aim * (strength * 13), v = new Vector2(-aim.Y, aim.X) * (strength * 7);
        Stroke(pt - u, pt + u, 3, Silver * (.26f * strength));
        Stroke(pt - u, pt + u, 1.35f, Color.White * strength);
        Stroke(pt - v, pt + v, 1.1f, Silver * strength);
    }

    // Use the four wings of the held art with its original (3, 3) pin.
    // The shaft follows its own axis so its width is independent of reach.
    private const float BladeScale = 1.52f;

    internal static void Spear(int type, Vector2 tip, Vector2 aim, Color light, bool heavy, float edge)
    {
        var texture = TextureAssets.Projectile[type].Value;
        float angle = aim.ToRotation() + MathHelper.Pi * .75f;
        var tint = Color.Lerp(light, Color.White, .80f);
        Vector2 v = new(-aim.Y, aim.X);
        if (aim.X < 0) v = -v;
        float shine = Math.Clamp(edge / MaxLight, 0, 1);
        Main.EntitySpriteDraw(ShaftTexture(), tip - Main.screenPosition, null,
            tint, angle, Vector2.Zero, new Vector2(PoleScale), SpriteEffects.None);
        Main.EntitySpriteDraw(texture, tip - Main.screenPosition, new Rectangle(0, 0, 26, 26),
            tint, angle, new Vector2(3), new Vector2(BladeScale), SpriteEffects.None);
        Stroke(tip - aim * 7.5f - v * .7f, tip - aim * 20 - v * .7f, 1.42f,
            Color.Lerp(new Color(254, 178, 135), Color.White, shine) * .83f);
        if (edge > .25f) Edge(tip, aim, edge, heavy);
    }

    private static void Edge(Vector2 tip, Vector2 aim, float length, bool heavy)
    {
        var glow = ModContent.Request<Texture2D>("Ironwake/Content/TipRadiance").Value;
        float f = Math.Clamp(length / MaxLight, 0, 1);
        float stretch = length / 96f; // The falloff mask has 96 texels ahead of its pin.
        float strength = MathF.Sqrt(f);
        float width = (heavy ? 1.36f : 1.16f) * (.36f + .64f * strength);
        Vector2 pin = new(32, 32);
        float rot = aim.ToRotation();
        // Premultiplied RGB with zero alpha adds light to the underlying
        // scene. Both layers are soft intensity masks, no polygon or outline.
        Main.EntitySpriteDraw(glow, tip - Main.screenPosition, null,
            new Color(255, 230, 226, 0) * (.90f * strength), rot, pin, new Vector2(stretch, width), SpriteEffects.None);
        Main.EntitySpriteDraw(glow, tip - Main.screenPosition, null,
            new Color(240, 219, 185, 0) * (.63f * f), rot, pin, new Vector2(stretch, width * .42f), SpriteEffects.None);
        if (f < .48f) return;
        Vector2 side = new(-aim.Y, aim.X);
        for (int i = 0; i < 4; i++) {
            Vector2 pos = tip + aim * ((.15f + i * .19f) * length) +
                side * ((i % 2 == 0 ? -1 : 1) * (5 + 2 * i) * (1.55f - f));
            Glint(pos, aim, (.08f + .11f * (i % 3)) * f);
        }
    }

    internal static void Phantom(Vector2 pt, Vector2 velocity, int age, float lane, int life, bool perched = false, bool settled = false)
    {
        var pixels = ModContent.Request<Texture2D>("Ironwake/Content/SpiritPixels").Value;
        int beat = (age / 2 + (int)MathF.Round((lane + 1) * 3)) & 3;
        int frame = settled ? (age % 45 < 3 ? 1 : 2) : beat == 3 ? 1 : beat;
        float fade = Math.Min(1f, Math.Min(age / 3f, life / 7f));
        float rot = MathF.Round(velocity.ToRotation() / MathHelper.PiOver4) * MathHelper.PiOver4;
        Vector2 dir = rot.ToRotationVector2();
        var pin = new Vector2(12, 10);
        var region = new Rectangle(0, 20 * frame, 22, 20);
        // No soft halo or stretched sprites. Two sparse motes keep a spectral tail.
        for (int i = 0; !perched && i < 2; i++) {
            Vector2 mote = pt - dir * (13 + i * 4);
            Stroke(mote, mote - dir * (1.4f - i * .6f), 1.1f, Coral * (fade * (.65f - .34f * i)));
        }
        var at = new Vector2(MathF.Round(pt.X), MathF.Round(pt.Y));
        Main.EntitySpriteDraw(pixels, at - Main.screenPosition, region, new Color(255, 246, 249, 193) * fade,
            rot, pin, Vector2.One, SpriteEffects.None);
    }

    internal static void Land(Vector2 tip, Vector2 aim, int t, bool ready)
    {
        float approach = 1 - MathHelper.SmoothStep(0, 1, Math.Min(t / 9f, 1));
        float side = aim.X < 0 ? -1 : 1;
        Vector2 perch = tip - new Vector2(0, 5);
        Vector2 offset = new(side * approach * 23, -approach * 27);
        offset.Y += MathF.Sin(t * .55f) * approach * 4;
        if (ready) {
            Stroke(perch - Vector2.UnitX, tip - new Vector2(1, 1), 1, Red);
            Glint(tip, aim, .38f + .10f * MathF.Cos((t - 9) * .16f));
        }
        Phantom(perch + offset, Vector2.UnitX * side, t, 0, 30, true, ready);
    }

    internal static void Release(Vector2 start, Vector2 end, Vector2 aim, int age)
    {
        if (age > 7) return;
        float fade = 1 - age / 8f;
        Vector2 normal = new(-aim.Y, aim.X);
        Vector2 mid = Vector2.Lerp(start, end, .56f);
        Stroke(start, end, 4f * fade, Red * (.32f * fade));
        Stroke(start, end, 1.25f, Silver * fade);
        for (int side = -1; side <= 1; side += 2) {
            Vector2 offset = normal * (side * (3 + 2.6f * age));
            Vector2 joint = mid + offset;
            Vector2 back = Vector2.Lerp(start, mid, age * .11f) + offset * .3f;
            Stroke(back, joint, 2.7f * fade, Red * fade);
            Stroke(joint, end + offset * .25f, 2f * fade, Coral * fade);
            Stroke(joint, joint - aim * 20, 1, Silver * (.6f * fade));
        }
        Glint(end, aim, 1.5f - age * .33f);
    }

    internal static void Wound(NPC n, Vector2 aim, int t)
    {
        if (t > 6) return;
        Vector2 axis = aim.RotatedBy(aim.X < 0 ? .62f : -.62f);
        Vector2 pt = n.Center;
        float half = Math.Clamp((n.width + n.height) * .28f, 10, 38);
        if (t < 0) {
            Stroke(pt - axis * half, pt + axis * half, 2.2f, new Color(37, 23, 47) * .58f);
            Stroke(pt - axis * half, pt + axis * half, 1, Silver);
            return;
        }
        float fade = 1 - t / 7f;
        for (int s = -1; s <= 1; s += 2) {
            Vector2 from = pt + axis * (s * t * 4);
            Vector2 to = pt + axis * (s * (half + t * 5));
            Stroke(from, to, 4 * fade, Red * (.77f * fade));
            Stroke(from, to, 1.7f * fade, Color.White * fade);
            Stroke(to, to + axis.RotatedBy(.48f) * (s * 7), 1, Coral * fade);
        }
        Glint(pt, axis, 1.25f - .26f * t);
    }

}
