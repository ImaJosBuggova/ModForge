using System.Buffers.Binary;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Entities;
using ModForge.Client.Items;
using ModForge.Client.Rendering;
using ModForge.Client.Scenes;
using ModForge.Core.Network;

var tracker = new ItemDropTracker();
var state = new ItemDropStateData
{
    Id = 42, ItemId = "test:é", Count = 1, Durability = 5,
    PositionX = 1, PositionY = -2, PositionZ = 3
};
NetworkPacket State() => new(ItemDropProtocol.State, state.Serialize());
Check(!tracker.Process(new NetworkPacket(99, [])), "unrelated packet");
Check(tracker.Process(State()) && tracker.Count == 1 && tracker.TryGet(42, out var first) &&
      first.ItemId == state.ItemId && first.Durability == 5, "late-join state");
state.Count = 1;
state.PositionX = 4;
Check(tracker.Process(State()) && tracker.Count == 1 && tracker.TryGet(42, out var updated) &&
      updated.Count == 1 && updated.PositionX == 4, "state upsert");
var malformed = state.Serialize();
BinaryPrimitives.WriteInt32LittleEndian(malformed.AsSpan(8), int.MaxValue);
Check(tracker.Process(new(ItemDropProtocol.State, malformed)) && tracker.Count == 1, "bad string length");
malformed = state.Serialize();
malformed[12] = 0xff;
Check(tracker.Process(new(ItemDropProtocol.State, malformed)) && tracker.Count == 1, "invalid UTF-8");
Check(tracker.Process(new(ItemDropProtocol.State, state.Serialize()[..^1])) && tracker.Count == 1, "truncated state");
state.PositionY = float.NaN;
state.Id = 43;
Check(tracker.Process(State()) && tracker.Count == 1, "invalid coordinates");
state.PositionY = 0;
state.Count = 0;
Check(tracker.Process(State()) && tracker.Count == 1, "invalid count");
Check(tracker.Process(new(ItemDropProtocol.Removal, [42])) && tracker.Count == 1, "truncated removal");
Check(tracker.Process(new(ItemDropProtocol.Removal, new ItemDropRemovalData { Id = 42 }.Serialize())) &&
      tracker.Count == 0, "pickup/despawn removal");
state.Count = 1;
tracker.Process(State());
tracker.Clear();
Check(tracker.Count == 0, "scene teardown");

using var game = new ModForge.Client.ModForge();
game.Components.Add(new RenderCheck(game));
game.Run();
Console.WriteLine("Item drop client probe passed.");

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

sealed class RenderCheck(ModForge.Client.ModForge game) : GameComponent(game)
{
    public override void Update(GameTime gameTime)
    {
        var GraphicsDevice = game.GraphicsDevice;
        var scene = new GameScene(game);
        using var renderer = new ItemRenderer(scene);
        using var target = new RenderTarget2D(GraphicsDevice, 64, 64, false, SurfaceFormat.Color, DepthFormat.Depth16);
        GraphicsDevice.SetRenderTarget(target);
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
        var view = Matrix.CreateLookAt(new Vector3(1, 1, 2), Vector3.Zero, Vector3.Up);
        var projection = Matrix.CreateOrthographic(1, 1, 0.1f, 10);
        foreach (var item in new Item?[] { new ModelItem(), new BlockItem(), new EmptyItem(), null })
        {
            GraphicsDevice.Clear(Color.Black);
            renderer.DrawDropped(item!, Matrix.Identity, view, projection);
            var pixels = new Color[64 * 64];
            target.GetData(pixels);
            if (!pixels.Any(pixel => pixel.R != 0 || pixel.G != 0 || pixel.B != 0))
                throw new Exception($"Missing dropped rendering: {item?.Id ?? "unknown"}");
        }
        GraphicsDevice.SetRenderTarget(null);
        game.Exit();
    }
}

class ModelItem : Item
{
    public override string Id => "test:model";
    public override string Name => "Model";
    public override string Icon => "";
    public override Color Color => Color.Red;
    public override void Use(GameScene scene) { }
}

sealed class EmptyItem : ModelItem
{
    public override IReadOnlyList<ItemPart> Model => [];
}

sealed class BlockItem : ModelItem
{
    // Unknown block types use the existing block-texture fallback.
    public override Type BlockType => typeof(BlockItem);
}
