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

namespace ModForge.Client.Entities;

public class Player(GameScene scene) : Entity(scene)
{
    public PlayerMovement Movement { get; private set; }
    public PlayerPhysics Physics { get; private set; }
    public PlayerNetworkSync NetworkSync { get; private set; }

    public const float MaxBlockSelectDistance = 5f;
    public Block SelectedBlock { get; private set; }

    BoundingBoxRenderer boundingBoxRenderer;
    BasicEffect boundingBoxEffect;
    private readonly PhysicsClock physicsClock = new();
    private Vector3 previousPhysicsPosition;
    private bool physicsPositionInitialized;
    private bool pendingJump;

    public override BoundingBox Bounds => PlayerBounds;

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
        if (!ReferenceEquals(Game.Scene, scene) || !scene.HasInitialState || IsDead)
        {
            ResetPhysicsTimeline();
            return;
        }
        if (scene.IsLoading)
        {
            ResetPhysicsTimeline();
            scene.Camera.Position = Position + new Vector3(0, 1.8f, 0);
            return;
        }
        float delta = (float)gameTime.ElapsedGameTime.TotalSeconds;

        // Movement
        bool worldReady = scene.IsChunkReady(Position);
        if (worldReady)
        {
            if (!physicsPositionInitialized)
            {
                previousPhysicsPosition = Position;
                physicsPositionInitialized = true;
            }
            if (scene.IsPaused) pendingJump = false;
            else pendingJump |= scene.InputManager.IsJustPressed("Jump");
            physicsClock.Advance(gameTime.ElapsedGameTime.TotalSeconds);
            while (physicsClock.TakeStep())
            {
                previousPhysicsPosition = Position;
                Vector3 beforeMovement = Position;
                if (!scene.IsPaused)
                {
                    Vector3 horizontal = Movement.GetHorizontalMovement((float)PhysicsClock.Step, scene.Camera.Rotation);
                    Physics.MoveHorizontal(horizontal);
                    if (Position != beforeMovement) NetworkSync.EnsurePath(beforeMovement);
                }
                Physics.Update((float)PhysicsClock.Step, pendingJump && !scene.IsPaused,
                    !scene.IsPaused && scene.InputManager.IsPressed("Jump"));
                pendingJump = false;
                if (Physics.JustLanded)
                {
                    NetworkSync.SendTransform(Position, scene.Camera.Rotation);
                    Client.TrySend(new(4, []));
                }
            }
        }
        else ResetPhysicsTimeline();

        // update camera
        var mouse = Mouse.GetState();
        var center = new Point(
            GraphicsDevice.Viewport.Width / 2,
            GraphicsDevice.Viewport.Height / 2
        );

        var cameraPosition = worldReady && physicsPositionInitialized
            ? Vector3.Lerp(previousPhysicsPosition, Position, physicsClock.Alpha) : Position;
        scene.Camera.Position = cameraPosition + new Vector3(0, 1.8f, 0);
        if (!scene.IsPaused)
            scene.Camera.Rotation = new Quaternion(MathHelper.Clamp(
                scene.Camera.Rotation.X - ((mouse.Y - center.Y) * GameSettings.Current.MouseSensitivity), -MathHelper.PiOver2 + 0.01f, MathHelper.PiOver2 - 0.01f),
                scene.Camera.Rotation.Y - ((mouse.X - center.X) * GameSettings.Current.MouseSensitivity),
                scene.Camera.Rotation.Z,
                scene.Camera.Rotation.W
            );

        // Networking
        NetworkSync.Update(delta);
        // update selected block
        try
        {
            SelectedBlock = null;
        
            Ray ray = new (scene.Camera.Position, scene.Camera.Forward);

            float closest = MaxBlockSelectDistance;

            var end = ray.Position + ray.Direction * closest;
            var bounds = new BoundingBox(Vector3.Min(ray.Position, end), Vector3.Max(ray.Position, end));
            foreach (var chunk in scene.ChunksIntersecting(bounds))
            {
                if (chunk.Octree.Raycast(ray, closest, out var block, out float distance))
                {
                    closest = distance;
                    SelectedBlock = block;
                }
            }
        }
        catch(Exception)
        {
            // Ingored
        }
    }

    internal void ResetPhysicsTimeline()
    {
        physicsClock.Reset();
        physicsPositionInitialized = false;
        pendingJump = false;
    }

    internal void UpdateRenderCamera(double elapsedSinceUpdate)
    {
        if (!physicsPositionInitialized || scene.IsLoading || IsDead) return;
        float alpha = MathHelper.Clamp(physicsClock.Alpha + (float)(elapsedSinceUpdate / PhysicsClock.Step), 0f, 1f);
        scene.Camera.Position = Vector3.Lerp(previousPhysicsPosition, Position, alpha) + new Vector3(0, 1.8f, 0);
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
