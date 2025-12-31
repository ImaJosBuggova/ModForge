using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Client.World;

namespace ModForge.Client.Player;

public class Player(GameScene scene) : Object3D(scene)
{
    public PlayerMovement Movement { get; private set; }
    public PlayerPhysics Physics { get; private set; }
    public PlayerNetworkSync NetworkSync { get; private set; }

    public const float MaxBlockSelectDistance = 5f;
    public Block SelectedBlock { get; private set; }

    float _mouseSensitivity = 0.003f;
    
    BoundingBoxRenderer boundingBoxRenderer;
    BasicEffect boundingBoxEffect;

    public readonly Dictionary<string, Stat> Stats = new()
    {
        { "Health", new Stat<int>(20) }
    };

    public BoundingBox PlayerBounds
    {
        get
        {
            Vector3 min = Position + new Vector3(-0.3f, 0f, -0.3f);
            Vector3 max = Position + new Vector3(0.3f, 1.9f, 0.3f);
            return new BoundingBox(min, max);
        }
    }

    public override void Initialize()
    {
        Movement = new PlayerMovement(scene, 5f);
        Physics = new PlayerPhysics(this);
        NetworkSync = new PlayerNetworkSync(this);

        boundingBoxRenderer = new BoundingBoxRenderer(GraphicsDevice);
        boundingBoxEffect = new BasicEffect(GraphicsDevice)
        {
            VertexColorEnabled = true
        };
    }

    public override void Update(GameTime gameTime)
    {
        float delta = (float)gameTime.ElapsedGameTime.TotalSeconds;

        // Movement
        Vector3 horizontal = Movement.GetHorizontalMovement(delta, scene.Camera.Rotation);
        Physics.MoveHorizontal(horizontal);
        Physics.Update(delta);

        // update camera
        var mouse = Mouse.GetState();
        var center = new Point(
            GraphicsDevice.Viewport.Width / 2,
            GraphicsDevice.Viewport.Height / 2
        );

        Game.Scene.Camera.Position = Position + new Vector3(0, 1.8f, 0);
        Game.Scene.Camera.Rotation = new Quaternion(MathHelper.Clamp(
            Game.Scene.Camera.Rotation.X - ((mouse.Y - center.Y) * _mouseSensitivity), -MathHelper.PiOver2 + 0.01f, MathHelper.PiOver2 - 0.01f), 
            Game.Scene.Camera.Rotation.Y - ((mouse.X - center.X) * _mouseSensitivity), 
            Game.Scene.Camera.Rotation.Z, 
            Game.Scene.Camera.Rotation.W
        );

        // Networking
        NetworkSync.Update(delta);

        // update selected block
        try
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
        catch(Exception ex)
        {
            // Ingored
        }
    }

    public override void Draw(GameTime gameTime)
    {
        base.Draw(gameTime);

        // draw selected block bounds
        if (SelectedBlock != null)
        {
            boundingBoxEffect.World = SelectedBlock.World;
            boundingBoxEffect.View = Game.Scene.Camera.View;
            boundingBoxEffect.Projection = Game.Scene.Camera.Projection;
            
            boundingBoxRenderer.Draw(boundingBoxEffect);
        }
    }
}
