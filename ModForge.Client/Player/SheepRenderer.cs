using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Rendering;
using ModForge.Client.Scenes;
using ModForge.Core.Network;

namespace ModForge.Client.Player;

public sealed class SheepRenderer(GameScene scene, EntityStateData state) : Object3D(scene)
{
    private BlockModelRenderer renderer;
    private BasicEffect effect;
    public long Id { get; } = state.Id;
    public BoundingBox Bounds => new(Position + new Vector3(-0.45f, 0, -1f), Position + new Vector3(0.45f, 1.28f, 0.65f));

    public override void Initialize()
    {
        renderer = new BlockModelRenderer(GraphicsDevice);
        effect = new BasicEffect(GraphicsDevice) { LightingEnabled = false };
        Apply(state);
    }

    public void Apply(EntityStateData data) => Position = new(data.PositionX, data.PositionY, data.PositionZ);

    public override void Draw(GameTime gameTime)
    {
        var previousDepth = GraphicsDevice.DepthStencilState;
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;
        effect.View = scene.Camera.View;
        effect.Projection = scene.Camera.Projection;
        var body = Matrix.CreateTranslation(Position);
        Part(new(0.85f, 0.72f, 1.15f), new(0, 0.83f, 0), Color.WhiteSmoke, body);
        Part(new(0.52f, 0.52f, 0.48f), new(0, 1.02f, -0.67f), Color.WhiteSmoke, body);
        Part(new(0.4f, 0.32f, 0.08f), new(0, 0.96f, -0.94f), Color.DarkGray, body);
        Part(new(0.07f, 0.07f, 0.02f), new(-0.13f, 1.08f, -0.99f), Color.Black, body);
        Part(new(0.07f, 0.07f, 0.02f), new(0.13f, 1.08f, -0.99f), Color.Black, body);
        Part(new(0.2f, 0.48f, 0.2f), new(-0.28f, 0.24f, -0.38f), Color.DarkGray, body);
        Part(new(0.2f, 0.48f, 0.2f), new(0.28f, 0.24f, -0.38f), Color.DarkGray, body);
        Part(new(0.2f, 0.48f, 0.2f), new(-0.28f, 0.24f, 0.38f), Color.DarkGray, body);
        Part(new(0.2f, 0.48f, 0.2f), new(0.28f, 0.24f, 0.38f), Color.DarkGray, body);
        GraphicsDevice.DepthStencilState = previousDepth;
    }

    private void Part(Vector3 scale, Vector3 offset, Color color, Matrix parent)
    {
        effect.DiffuseColor = color.ToVector3() * scene.WorldLight;
        effect.World = Matrix.CreateScale(scale) * Matrix.CreateTranslation(offset) * parent;
        renderer.Draw(effect);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { renderer?.Dispose(); effect?.Dispose(); }
        base.Dispose(disposing);
    }
}