using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Rendering;
using ModForge.Client.Scenes;
using ModForge.Core.Network;

namespace ModForge.Client.Player;

public sealed class RemotePlayer(GameScene scene, PlayerStateData state, bool sleeping = false) : Object3D(scene)
{
    private BlockModelRenderer renderer;
    private BasicEffect effect;
    private Vector3 target;
    private float yaw;
    private float pitch;
    private float walkPhase;
    private float hitRemaining;
    private bool moving;
    private string heldItemId = "";
    public int Id { get; } = state.Id;
    public string Username { get; } = state.Username;
    public BoundingBox Bounds => new(Position + new Vector3(-0.3f, 0, -0.3f),
        Position + new Vector3(0.3f, 1.9f, 0.3f));

    public override void Initialize()
    {
        renderer = new BlockModelRenderer(GraphicsDevice);
        effect = new BasicEffect(GraphicsDevice) { LightingEnabled = false };
        Apply(state, true);
    }

    public void Apply(PlayerStateData data, bool immediate = false)
    {
        var t = data.Transform;
        target = new Vector3(t.PositionX, t.PositionY, t.PositionZ);
        yaw = t.RotationY;
        pitch = t.RotationX;
        heldItemId = data.HeldItemId;
        if (immediate) Position = target;
    }

    public void ShowHit() => hitRemaining = 0.3f;

    public override void Update(GameTime gameTime)
    {
        float delta = (float)gameTime.ElapsedGameTime.TotalSeconds;
        hitRemaining = Math.Max(0, hitRemaining - delta);
        if (sleeping) return;
        var previous = Position;
        Position = Vector3.Lerp(Position, target, MathHelper.Clamp(delta * 12f, 0, 1));
        moving = Vector3.DistanceSquared(previous, Position) > 0.000001f;
        if (moving) walkPhase += delta * 10f;
    }

    public override void Draw(GameTime gameTime)
    {
        var previousDepth = GraphicsDevice.DepthStencilState;
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;
        effect.View = scene.Camera.View;
        effect.Projection = scene.Camera.Projection;
        var body = Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(Position);
        float swing = moving ? (float)Math.Sin(walkPhase) * 0.55f : 0f;
        float headPitch = sleeping ? 0.2f : pitch;
        Color shirt = sleeping ? Color.DarkSlateGray : Color.SteelBlue;
        Part(new(0.6f, 0.75f, 0.3f), new(0, 1.05f, 0), shirt, Matrix.Identity, body);
        Part(new(0.5f, 0.5f, 0.5f), new(0, 1.68f, 0), Color.Tan, Matrix.CreateRotationX(headPitch), body);
        Part(new(0.23f, 0.72f, 0.28f), new(-0.42f, 1.06f, 0), shirt, Matrix.CreateRotationX(swing), body);
        Part(new(0.23f, 0.72f, 0.28f), new(0.42f, 1.06f, 0), shirt, Matrix.CreateRotationX(-swing), body);
        Part(new(0.27f, 0.67f, 0.28f), new(-0.16f, 0.335f, 0), Color.MidnightBlue, Matrix.CreateRotationX(-swing), body);
        Part(new(0.27f, 0.67f, 0.28f), new(0.16f, 0.335f, 0), Color.MidnightBlue, Matrix.CreateRotationX(swing), body);
        var head = Matrix.CreateRotationX(headPitch) * Matrix.CreateTranslation(0, 1.68f, 0) * body;
        var eyeSize = sleeping ? new Vector3(0.1f, 0.02f, 0.02f) : new Vector3(0.08f, 0.08f, 0.02f);
        Part(eyeSize, new(-0.12f, 0.04f, -0.255f), Color.Black, Matrix.Identity, head);
        Part(eyeSize, new(0.12f, 0.04f, -0.255f), Color.Black, Matrix.Identity, head);
        if (!sleeping && !string.IsNullOrEmpty(heldItemId))
        {
            var hand = Matrix.CreateRotationX(swing + pitch * 0.4f) *
                Matrix.CreateTranslation(-0.42f, 0.7f, -0.14f) * body;
            if (heldItemId == CombatProtocol.Sword)
            {
                Part(new(0.1f, 0.3f, 0.1f), new(0, 0.12f, 0), new Color(99, 69, 45), Matrix.Identity, hand);
                Part(new(0.32f, 0.07f, 0.12f), new(0, 0.3f, 0), new Color(102, 110, 117), Matrix.Identity, hand);
                Part(new(0.14f, 0.6f, 0.08f), new(0, 0.62f, 0), new Color(198, 208, 211), Matrix.Identity, hand);
            }
            else if (heldItemId == CombatProtocol.Bow)
            {
                Part(new(0.09f, 0.65f, 0.1f), new(0, 0.3f, 0), new Color(139, 94, 55), Matrix.Identity, hand);
                Part(new(0.08f, 0.3f, 0.09f), new(-0.05f, 0.72f, 0), new Color(139, 94, 55), Matrix.CreateRotationZ(-0.3f), hand);
                Part(new(0.025f, 0.9f, 0.025f), new(-0.17f, 0.35f, 0), new Color(220, 216, 199), Matrix.Identity, hand);
            }
            else
                Part(new(0.24f, 0.24f, 0.24f), new(0, 0.1f, 0), Color.LightGray, Matrix.Identity, hand);
        }
        GraphicsDevice.DepthStencilState = previousDepth;
    }

    private void Part(Vector3 scale, Vector3 offset, Color color, Matrix rotation, Matrix parent)
    {
        effect.DiffuseColor = Color.Lerp(color, Color.Red, hitRemaining > 0 ? 0.75f : 0f).ToVector3() * scene.WorldLight;
        effect.World = Matrix.CreateScale(scale) * rotation * Matrix.CreateTranslation(offset) * parent;
        renderer.Draw(effect);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            renderer?.Dispose();
            effect?.Dispose();
        }
        base.Dispose(disposing);
    }
}
