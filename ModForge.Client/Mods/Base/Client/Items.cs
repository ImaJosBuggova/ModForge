using System;
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

namespace ModForge.Client.Mods.Base;

public sealed class SurveyTool : ItemDefinition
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

public sealed class Clock : ItemDefinition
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

public sealed class Signal : ItemDefinition
{
    public override string Id => "base:signal";
    public override string Name => "Position signal";
    public override string Icon => "!";
    public override Color Color => new(151, 59, 49);
    public override void Use(GameScene scene)
    {
        var position = scene.Player.Position;
        string message = FormattableString.Invariant($"Position: {position.X:0}, {position.Y:0}, {position.Z:0}");
        if (!ItemActions.SendChat(message)) scene.Chat.AddMessage("Could not send position signal.");
    }
}

public sealed class Sword : ItemDefinition
{
    public override string Id => "base:sword";
    public override string Name => "Sword";
    public override string Icon => "S";
    public override Color Color => new(105, 117, 128);
    public override void Use(GameScene scene) { }
}

public sealed class Bow : ItemDefinition
{
    public override string Id => "base:bow";
    public override string Name => "Bow";
    public override string Icon => "B";
    public override Color Color => new(131, 92, 54);
    public override void Use(GameScene scene) { }
}

public sealed class Arrow : ItemDefinition
{
    public override string Id => "base:arrow";
    public override string Name => "Arrow";
    public override string Icon => "A";
    public override Color Color => new(122, 113, 90);
    public override void Use(GameScene scene) { }
}