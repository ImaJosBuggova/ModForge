using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

namespace BaseMod.Client;

public sealed class SurveyTool : Item
{
    public override string Id => "base:survey";
    public override string Name => "Survey tool";
    public override string Icon => "S";
    public override Color Color => new(49, 100, 103);
    public override void Use(GameScene scene)
    {
        var block = scene.Player.SelectedBlock;
        scene.Chat.AddMessage(block == null ? "No block in reach." :
            $"{block.GetType().Name} at {block.Position.X:0}, {block.Position.Y:0}, {block.Position.Z:0}.");
    }
}
