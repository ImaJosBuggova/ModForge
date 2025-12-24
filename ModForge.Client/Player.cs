using System.Linq;
using Microsoft.Xna.Framework;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Client.World;

namespace ModForge.Client;

public class Player(Scene scene) : Object3D(scene)
{
    public const float MaxBlockSelectDistance = 5f;
    public Block SelectedBlock { get; private set; }

    public override void Update(GameTime gameTime)
    {
        SelectedBlock = null;
        
        Ray ray = new (Game.Scene.Camera.Position, Game.Scene.Camera.Forward);

        float closest = MaxBlockSelectDistance;

        foreach (var block in Game.Scene.OfType<Chunk>().SelectMany(c => c.OfType<Block>()))
        {
            float? hit = ray.Intersects(block.BoundingBox);

            if (hit.HasValue && hit.Value < closest)
            {
                closest = hit.Value;
                SelectedBlock = block;
            }
        }
    }
}