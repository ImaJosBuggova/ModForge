using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Core;

namespace ModForge.Client.Player;

public class Player(GameScene scene) : Object3D(scene)
{
    public PlayerMovement Movement { get; private set; }
    public PlayerPhysics Physics { get; private set; }
    public PlayerNetworkSync NetworkSync { get; private set; }

    public const float MaxBlockSelectDistance = 5f;
    public Block SelectedBlock { get; private set; }

    BoundingBoxRenderer boundingBoxRenderer;
    BasicEffect boundingBoxEffect;

    public bool IsDead => Stats.Get<int>("Health").Value <= 0;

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
        Stats.Add("Health", 20);
        Stats.Add("MaxHealth", 20);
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
        if (!ReferenceEquals(Game.Scene, scene) || !scene.HasInitialState || IsDead) return;
        float delta = (float)gameTime.ElapsedGameTime.TotalSeconds;

        // Movement
        bool worldReady = scene.IsChunkReady(Position);
        if (worldReady)
        {
            if (!scene.IsPaused)
            {
                Vector3 horizontal = Movement.GetHorizontalMovement(delta, scene.Camera.Rotation);
                Physics.MoveHorizontal(horizontal);
            }
            Physics.Update(delta);
        }

        // update camera
        var mouse = Mouse.GetState();
        var center = new Point(
            GraphicsDevice.Viewport.Width / 2,
            GraphicsDevice.Viewport.Height / 2
        );

        scene.Camera.Position = Position + new Vector3(0, 1.8f, 0);
        if (!scene.IsPaused)
            scene.Camera.Rotation = new Quaternion(MathHelper.Clamp(
                scene.Camera.Rotation.X - ((mouse.Y - center.Y) * GameSettings.Current.MouseSensitivity), -MathHelper.PiOver2 + 0.01f, MathHelper.PiOver2 - 0.01f),
                scene.Camera.Rotation.Y - ((mouse.X - center.X) * GameSettings.Current.MouseSensitivity),
                scene.Camera.Rotation.Z,
                scene.Camera.Rotation.W
            );

        // Networking
        NetworkSync.Update(delta);
        if (worldReady && Physics.JustLanded)
        {
            PlayerNetworkSync.SendTransform(Position, scene.Camera.Rotation);
            Client.TrySend(new(4, []));
        }

        // update selected block
        try
        {
            SelectedBlock = null;
        
            Ray ray = new (scene.Camera.Position, scene.Camera.Forward);

            float closest = MaxBlockSelectDistance;

            foreach (var block in scene.OfType<Chunk>().SelectMany(c => c.OfType<Block>()))
            {
                float? hit = ray.Intersects(block.BoundingBox);

                if (hit.HasValue && hit.Value < closest)
                {
                    closest = hit.Value;
                    SelectedBlock = block;
                }
            }
        }
        catch(Exception)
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
            boundingBoxEffect.View = scene.Camera.View;
            boundingBoxEffect.Projection = scene.Camera.Projection;
            
            boundingBoxRenderer.Draw(boundingBoxEffect);
        }
    }
}
