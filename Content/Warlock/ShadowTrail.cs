using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;

namespace Ironwake.Content.Warlock;

// Keep the outfit, pose and direction from the tick on which each echo was made.
// Store draw positions in world coordinates so camera movement cannot smear the trail.
internal sealed class ShadowTrail
{
    private sealed class Pose
    {
        internal readonly List<DrawData> Parts = new(24);
        internal Vector2 Center;
        internal ulong Tick;
        internal bool Fast;
    }

    private readonly Pose[] poses = { new(), new(), new(), new(), new() };
    private readonly List<DrawData> echoes = new(128);
    private int next;
    private ulong lastTick, lastCapture;
    private Vector2 lastCenter;
    private bool tracking;

    internal void Clear()
    {
        if (!tracking) return;
        foreach (var pose in poses) pose.Parts.Clear();
        echoes.Clear();
        tracking = false;
        next = 0;
        lastCapture = 0;
    }

    internal void Draw(ref PlayerDrawSet info, ulong tick, Vector2 camera)
    {
        var cache = info.DrawDataCache;
        if (cache.Count == 0 || info.shadow != 0 || info.hideEntirePlayer) return;
        Vector2 center = info.Position + info.drawPlayer.Size * .5f;
        Vector2 delta = center - lastCenter;
        if (tracking && (tick - lastTick > 3 || delta.LengthSquared() > 72 * 72)) Clear();
        if (!tracking || tick != lastTick) {
            float speed = tracking ? delta.Length() / Math.Max(1f, tick - lastTick) : 0;
            bool fast = speed >= 12f;
            if (speed >= 1.5f && tick - lastCapture >= (fast ? 2UL : 3UL)) {
                lastCapture = tick;
                Pose snap = poses[next];
                next = (next + 1) % poses.Length;
                snap.Tick = tick;
                snap.Center = center;
                snap.Fast = fast;
                snap.Parts.Clear();
                foreach (var piece in cache) {
                    if (piece.useDestinationRectangle || piece.color.A == 0 ||
                        piece.sourceRect is Rectangle r && (r.Width > 120 || r.Height > 120)) continue;
                    var part = piece;
                    part.position += camera;
                    part.shader = 0;
                    snap.Parts.Add(part);
                }
            }
            lastTick = tick;
            lastCenter = center;
            tracking = true;
        }

        echoes.Clear();
        for (int i = 0; i < poses.Length; i++) {
            Pose snap = poses[(next + i) % poses.Length];
            if (snap.Parts.Count == 0 || tick <= snap.Tick) continue;
            int life = snap.Fast ? 11 : 8;
            if (tick - snap.Tick >= (ulong)life) {
                snap.Parts.Clear();
                continue;
            }
            float fade = WarlockFx.EchoOpacity((int)(tick - snap.Tick), snap.Fast,
                Vector2.Distance(center, snap.Center));
            if (fade <= 0) continue;
            for (int pass = 0; pass < 2; pass++) {
                Vector2 lift = pass == 0 ? new Vector2(0, -2 * info.drawPlayer.gravDir) : Vector2.Zero;
                foreach (var piece in snap.Parts) {
                    var ghost = piece;
                    ghost.position += lift - camera;
                    ghost.color = WarlockFx.EchoTint(pass, fade * piece.color.A / 255f);
                    echoes.Add(ghost);
                }
            }
        }
        if (echoes.Count == 0) return;
        cache.InsertRange(0, echoes);
        if (info.projectileDrawPosition >= 0) info.projectileDrawPosition += echoes.Count;
    }
}
