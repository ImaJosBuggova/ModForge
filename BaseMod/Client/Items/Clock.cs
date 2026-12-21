using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

namespace BaseMod.Client;

public sealed class Clock : Item
{
    public override string Id => "base:clock";
    public override string Name => "World clock";
    public override string Icon => "T";
    public override Color Color => new(122, 91, 45);
    public override void Use(GameScene scene)
    {
        if (!scene.WorldTime.HasTime) { scene.Chat.AddMessage("World time unavailable."); return; }
        int minutes = (int)(scene.WorldTime.NormalizedTime * 1440);
        scene.Chat.AddMessage($"World time: {minutes / 60:00}:{minutes % 60:00}.");
    }
}
