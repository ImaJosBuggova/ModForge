using System;
using System.Collections.Generic;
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

public sealed class Signal : Item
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

public sealed class Sword : Item
{
    public override string Id => "base:sword";
    public override string Name => "Sword";
    public override string Icon => "S";
    public override int MaxDurability => 100;
    public override Color Color => new(105, 117, 128);
    public override IReadOnlyList<ItemPart> Model =>
    [
        new(new(0.1f, 0.3f, 0.1f), new(0, 0.12f, 0), new(99, 69, 45)),
        new(new(0.32f, 0.07f, 0.12f), new(0, 0.3f, 0), new(102, 110, 117)),
        new(new(0.14f, 0.6f, 0.08f), new(0, 0.62f, 0), new(198, 208, 211))
    ];
    public override void Use(GameScene scene) { }
}

public sealed class Shovel : Item
{
    public override string Id => "base:shovel";
    public override string Name => "Shovel";
    public override string Icon => "Sh";
    public override int MaxDurability => 100;
    public override Color Color => new(105, 117, 128);
    public override IReadOnlyList<ItemPart> Model =>
    [
        new(new(0.09f, 0.65f, 0.09f), new(0, 0.3f, 0), new(99, 69, 45)),
        new(new(0.28f, 0.32f, 0.08f), new(0, 0.75f, 0), new(198, 208, 211))
    ];
    public override void Use(GameScene scene) { }
}

public sealed class Bow : Item
{
    public override string Id => "base:bow";
    public override string Name => "Bow";
    public override string Icon => "B";
    public override Color Color => new(131, 92, 54);
    public override IReadOnlyList<ItemPart> Model =>
    [
        new(new(0.09f, 0.65f, 0.1f), new(0, 0.3f, 0), new(139, 94, 55)),
        new(new(0.08f, 0.3f, 0.09f), new(-0.05f, 0.72f, 0), new(139, 94, 55), -0.3f),
        new(new(0.025f, 0.9f, 0.025f), new(-0.17f, 0.35f, 0), new(220, 216, 199))
    ];
    public override void Use(GameScene scene) { }
}

public sealed class Arrow : Item
{
    public override string Id => "base:arrow";
    public override string Name => "Arrow";
    public override string Icon => "A";
    public override Color Color => new(122, 113, 90);
    public override void Use(GameScene scene) { }
}