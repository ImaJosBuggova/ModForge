using System.Linq;
using Microsoft.Xna.Framework;
using ModForge.Client.Scenes;

namespace ModForge.Client.App.World;

public sealed class TransparentChunkRenderer(GameScene scene) : GameObject(scene)
{
    public override void Initialize()
    {
        base.Initialize();
        DrawOrder = 1;
    }

    public override void Draw(GameTime gameTime)
    {
        foreach (var chunk in scene.TransparentChunks
                     .OrderByDescending(chunk => Vector3.DistanceSquared(
                         (chunk.Octree.Bounds.Min + chunk.Octree.Bounds.Max) * 0.5f, scene.Camera.Position)))
            chunk.DrawTransparent(gameTime);
    }
}
