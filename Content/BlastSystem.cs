using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.ModLoader;
using static Ironwake.Content.BlastFrames;

namespace Ironwake.Content;

// World-space effects are deliberately independent of the projectile. The
// wielder can move on the very next tick after a close wall hit.
public sealed class BlastSystem : ModSystem
{
    private struct Burst
    {
        public Vector2 Center;
        public SolidFace Face;
        public ulong Born;
        public float Radius;
        public int Skip;
        public bool DrawRing;
    }

    private readonly Burst[] bursts = new Burst[16];
    private int cursor;
    private Asset<Texture2D> atlas;
    internal Asset<Texture2D> Haft { get; private set; }
    internal Asset<Texture2D> Latch { get; private set; }
    private static readonly SoundStyle Impact = new("Ironwake/Content/Impact") {
        Volume = .73f, PitchVariance = .08f, MaxInstances = 3
    };

    public override void Load()
    {
        if (Main.dedServ) return;

        atlas = Mod.Assets.Request<Texture2D>("Content/ImpactAtlas", AssetRequestMode.AsyncLoad);
        Haft = Mod.Assets.Request<Texture2D>("Content/Haft", AssetRequestMode.AsyncLoad);
        Latch = Mod.Assets.Request<Texture2D>("Content/Latch", AssetRequestMode.AsyncLoad);
        // SoundStyle resolves its effect synchronously on first playback.
        if (SoundEngine.IsAudioSupported)
            Mod.Assets.Request<SoundEffect>("Content/Impact", AssetRequestMode.AsyncLoad);
    }

    public override void ClearWorld()
    {
        Array.Clear(bursts);
        cursor = 0;
    }

    internal static void Emit(Vector2 position, SolidFace face, float radius, int elapsed, bool drawRing = false)
    {
        if (Main.dedServ || Main.gameMenu || elapsed >= Count)
            return;
        var sys = ModContent.GetInstance<BlastSystem>();
        if ((uint)face > (uint)SolidFace.RightWall) face = SolidFace.None;
        sys.bursts[sys.cursor] = new Burst {
            Center = position, Face = face, Radius = radius, Born = Main.GameUpdateCount, Skip = elapsed, DrawRing = drawRing
        };
        sys.cursor = (sys.cursor + 1) % sys.bursts.Length;
        if (elapsed <= 3) {
            bool heavy = radius > RamRules.LightRadius;
            SoundEngine.PlaySound(Impact with {
                Pitch = heavy ? -.16f : .13f, Volume = heavy ? .76f : .51f
            }, position);
        }
    }

    public override void PostDrawTiles()
    {
        if (Main.dedServ || Main.gameMenu || atlas == null || !atlas.IsLoaded) return;
        bool began = false;
        foreach (ref Burst effect in bursts.AsSpan()) {
            if (effect.Radius <= 0) continue;
            ulong age = Main.GameUpdateCount - effect.Born;
            if (age >= Count) { effect.Radius = 0; continue; }
            int elapsed = (int)age + effect.Skip;
            bool heavy = effect.Radius > RamRules.LightRadius;
            int frame = Frame(elapsed, heavy);
            if (frame >= Count && (!effect.DrawRing || elapsed >= RamRules.RecoveryTicks)) {
                effect.Radius = 0;
                continue;
            }
            Vector2 position = effect.Center - Main.screenPosition;
            float padding = effect.Radius * 1.2f;
            if (position.X < -padding || position.X > Main.screenWidth + padding ||
                position.Y < -padding || position.Y > Main.screenHeight + padding) continue;
            if (!began) {
                Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp,
                    null, null, null, Main.GameViewMatrix.TransformationMatrix);
                began = true;
            }
            if (effect.DrawRing)
                MaceFx.Shock(effect.Center, RamRules.Front(elapsed, effect.Radius), elapsed, 0, heavy);
            if (frame >= Count) continue;
            var src = new Rectangle(X(frame), Y(frame, effect.Face), Size, Size);
            Main.spriteBatch.Draw(atlas.Value, position, src, Color.White, Angle(effect.Face),
                new Vector2(Size / 2f), effect.Radius / WaveRadius, SpriteEffects.None, 0f);
        }
        if (began) Main.spriteBatch.End();
    }
}
