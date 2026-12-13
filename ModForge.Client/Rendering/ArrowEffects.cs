using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Core.Network;

namespace ModForge.Client.Rendering;

public sealed class ArrowEffects(GameScene scene) : DrawableGameComponent(scene.Game)
{
    private const float Speed = 40f;
    private readonly List<Arrow> arrows = new();
    private BasicEffect effect;

    private sealed class Arrow
    {
        public Vector3 Origin;
        public Vector3 Direction;
        public float Distance;
        public float Traveled;
    }

    protected override void LoadContent() => effect = new BasicEffect(GraphicsDevice)
    {
        VertexColorEnabled = true,
        LightingEnabled = false,
        TextureEnabled = false
    };

    public bool Process(NetworkPacket packet)
    {
        if (packet.Code != CombatProtocol.ArrowEvent) return false;
        if (packet.Data.Length != 32) return true;
        var shot = packet.AsType<ArrowShotData>();
        var origin = new Vector3(shot.OriginX, shot.OriginY, shot.OriginZ);
        var direction = new Vector3(shot.DirectionX, shot.DirectionY, shot.DirectionZ);
        if (shot.ShooterId <= 0 || !float.IsFinite(origin.X) || !float.IsFinite(origin.Y) || !float.IsFinite(origin.Z) ||
            !float.IsFinite(direction.X) || !float.IsFinite(direction.Y) || !float.IsFinite(direction.Z) ||
            Math.Abs(origin.X) > 10_000_000 || Math.Abs(origin.Y) > 10_000_000 || Math.Abs(origin.Z) > 10_000_000 ||
            direction.LengthSquared() < 0.99f || direction.LengthSquared() > 1.01f) return true;
        var ray = new Ray(origin, direction);
        float distance = CombatProtocol.BowRange;
        foreach (var component in scene)
            if (component is Chunk chunk && chunk.Octree.Raycast(ray, distance, out _, out float blockDistance)) distance = blockDistance;
        if (shot.TargetId != 0 && scene.TryGetRemotePlayer(shot.TargetId, out var target))
        {
            float? hit = ray.Intersects(target.Bounds);
            if (hit.HasValue) distance = Math.Min(distance, hit.Value);
        }
        else if (shot.TargetId != 0 && Vector3.DistanceSquared(origin, scene.Camera.Position) > 1)
        {
            float? hit = ray.Intersects(scene.Player.PlayerBounds);
            if (hit.HasValue) distance = Math.Min(distance, hit.Value);
        }
        if (arrows.Count >= 128) arrows.RemoveAt(0);
        arrows.Add(new Arrow { Origin = origin, Direction = direction, Distance = distance });
        return true;
    }

    public override void Update(GameTime gameTime)
    {
        float delta = (float)gameTime.ElapsedGameTime.TotalSeconds;
        if (!float.IsFinite(delta) || delta <= 0) return;
        for (int index = arrows.Count - 1; index >= 0; index--)
        {
            arrows[index].Traveled += Speed * delta;
            if (arrows[index].Traveled > arrows[index].Distance + 0.6f) arrows.RemoveAt(index);
        }
    }

    public override void Draw(GameTime gameTime)
    {
        if (arrows.Count == 0) return;
        effect.View = scene.Camera.View;
        effect.Projection = scene.Camera.Projection;
        effect.World = Matrix.Identity;
        var depth = GraphicsDevice.DepthStencilState;
        var blend = GraphicsDevice.BlendState;
        try
        {
            GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
            GraphicsDevice.BlendState = BlendState.Opaque;
            foreach (var arrow in arrows)
            {
                float end = Math.Min(arrow.Traveled, arrow.Distance);
                float start = Math.Max(0, end - 0.7f);
                VertexPositionColor[] vertices =
                [
                    new(arrow.Origin + arrow.Direction * start, new Color(124, 84, 48)),
                    new(arrow.Origin + arrow.Direction * end, new Color(234, 230, 215))
                ];
                foreach (EffectPass pass in effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    GraphicsDevice.DrawUserPrimitives(PrimitiveType.LineList, vertices, 0, 1);
                }
            }
        }
        finally
        {
            GraphicsDevice.DepthStencilState = depth;
            GraphicsDevice.BlendState = blend;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) effect?.Dispose();
        base.Dispose(disposing);
    }
}