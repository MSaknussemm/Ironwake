using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using Terraria.ModLoader.UI;
using Terraria.UI;

namespace Ironwake.Content.Warlock;

// Only the UI position persists. Charge always starts full on entering a world.
public sealed class WarlockGaugePosition : ModPlayer
{
    internal Vector2 Fraction = new(.5f, .82f);
    public override void SaveData(TagCompound tag)
    {
        tag["x"] = Fraction.X;
        tag["y"] = Fraction.Y;
    }

    public override void LoadData(TagCompound tag)
    {
        if (tag.ContainsKey("x") && tag.ContainsKey("y"))
            Fraction = Vector2.Clamp(new Vector2(tag.GetFloat("x"), tag.GetFloat("y")), Vector2.Zero, Vector2.One);
    }
}

[Autoload(Side = ModSide.Client)]
public sealed class WarlockGauge : ModSystem
{
    private const int Cell = 14, Gap = 2, Height = 6;
    private const int Width = (Cell + Gap) * WarlockState.Capacity - Gap;
    private bool dragging, wasDown;
    private Vector2 grab;
    private static readonly Color[] Copper = {
        new(142, 55, 37), new(245, 154, 106), new(221, 108, 70),
        new(202, 82, 49), new(171, 60, 39), new(107, 40, 34)
    };

    public override void OnWorldUnload() => dragging = wasDown = false;

    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        int index = layers.FindIndex(layer => layer.Name == "Vanilla: Mouse Text");
        if (index >= 0)
            layers.Insert(index, new LegacyGameInterfaceLayer("Ironwake: Warlock Charge", Draw, InterfaceScaleType.UI));
    }

    private bool Draw()
    {
        var p = Main.LocalPlayer;
        bool pressed = Main.mouseLeft && !wasDown;
        wasDown = Main.mouseLeft;
        if (!p.active || p.dead || Main.mapFullscreen || Main.gameMenu || !p.GetModPlayer<WarlockPlayer>().Equipped) {
            dragging = false;
            return true;
        }

        var anchor = p.GetModPlayer<WarlockGaugePosition>();
        var state = p.GetModPlayer<WarlockPlayer>().State;
        Vector2 space = new(Math.Max(1, Main.screenWidth - Width), Math.Max(1, Main.screenHeight - Height));
        Vector2 corner = (space * anchor.Fraction).Floor();
        Vector2 mouse = Main.MouseScreen;
        var area = new Rectangle((int)corner.X - 3, (int)corner.Y - 5, Width + 6, Height + 10);
        bool hover = area.Contains(mouse.ToPoint());
        if (!Main.mouseLeft || !Main.hasFocus) dragging = false;
        if (pressed && hover && !p.mouseInterface && Main.mouseItem.IsAir) {
            dragging = true;
            grab = mouse - corner;
        }
        if (dragging) {
            corner = Vector2.Clamp(mouse - grab, Vector2.Zero, space).Floor();
            anchor.Fraction = corner / space;
        }
        if (hover || dragging) {
            p.mouseInterface = true;
            Main.isMouseLeftConsumedByUI = true;
        }

        for (int i = 0; i < WarlockState.Capacity; i++) {
            int fill = i < state.Charges ? Cell : i == state.Charges ? Cell * state.Progress / WarlockState.Recharge : 0;
            DrawCell((int)corner.X + i * (Cell + Gap), (int)corner.Y, fill);
        }

        if (hover && !dragging) {
            string text = Language.GetTextValue("Mods.Ironwake.Warlock.Meter",
                state.Charges, state.Multiplier(p.statLife, p.statLifeMax2).ToString("0.00"));
            if (state.Charges < WarlockState.Capacity)
                text += "\n" + Language.GetTextValue("Mods.Ironwake.Warlock.Remaining",
                    (WarlockState.Recharge - state.Progress + 59) / 60);
            if (state.Burning > 0)
                text += "\n" + Language.GetTextValue("Mods.Ironwake.Warlock.Burning", (state.Burning + 59) / 60);
            UICommon.TooltipMouseText(text + "\n" + Language.GetTextValue("Mods.Ironwake.Warlock.Move"));
        }
        return true;
    }

    // No housing or background. A faint copper dash keeps each empty slot locatable.
    private static void DrawCell(int x, int y, int fill)
    {
        var pixel = TextureAssets.MagicPixel.Value;
        if (fill < Cell)
            Main.spriteBatch.Draw(pixel, new Rectangle(x + fill, y + 2, Cell - fill, 2), MaceGeometry.Pixel, Copper[3] * .38f);
        if (fill == 0) return;
        for (int row = 0; row < Height; row++) {
            int trim = row == 0 || row == Height - 1 ? 1 : 0;
            int width = Math.Min(Cell - trim, fill) - trim;
            if (width > 0) Main.spriteBatch.Draw(pixel, new Rectangle(x + trim, y + row, width, 1), MaceGeometry.Pixel, Copper[row]);
        }
    }
}
