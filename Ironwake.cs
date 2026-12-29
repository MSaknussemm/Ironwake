using Terraria.ModLoader;

namespace Ironwake;

public sealed class Ironwake : Mod
{
    public override void HandlePacket(System.IO.BinaryReader reader, int whoAmI) =>
        Content.Warlock.WarlockPlayer.ReceiveCharge(reader, whoAmI);

    public override void Unload() => Content.DragonflyFx.Unload();
}
