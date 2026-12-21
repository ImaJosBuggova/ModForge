using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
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
    private readonly Dictionary<int, Arrow> pending = new();
    private BasicEffect effect;
    private double clock;

    private sealed class Arrow
    {
        public Vector3 Origin;
        public Vector3 Direction;
        public Vector3 VisualOffset;
        public float Distance;
        public float Traveled;
        public double Started;
    }

    protected override void LoadContent() => effect = new BasicEffect(GraphicsDevice)
    {
        VertexColorEnabled = true,
        LightingEnabled = false,
        TextureEnabled = false
    };

    public bool Process(NetworkPacket packet)
    {
        if (packet.Code == CombatProtocol.ShotResultCode)
        {
            if (packet.Data.Length is not (5 or 37) || packet.Data[4] > 1 ||
                (packet.Data[4] == 1) != (packet.Data.Length == 37))
            {
                Console.Error.WriteLine("Invalid predicted shot response.");
                return true;
            }
            int id = BinaryPrimitives.ReadInt32LittleEndian(packet.Data);
            if (!pending.Remove(id, out var predicted)) return true;
            if (packet.Data[4] == 0) arrows.Remove(predicted);
            else
            {
                var authoritativeShot = new NetworkPacket(CombatProtocol.ArrowEvent, packet.Data[5..]).AsType<ArrowShotData>();
                var corrected = CreateArrow(authoritativeShot);
                if (corrected == null) { arrows.Remove(predicted); return true; }
                predicted.Origin = corrected.Origin;
                predicted.Direction = corrected.Direction;
                predicted.VisualOffset = corrected.VisualOffset;
                predicted.Distance = corrected.Distance;
            }
            return true;
        }
        if (packet.Code != CombatProtocol.ArrowEvent) return false;
        if (packet.Data.Length != 32) return true;
        var shot = packet.AsType<ArrowShotData>();
        var arrow = CreateArrow(shot);
        if (arrow != null) Add(arrow);
        return true;
    }

    public void Predict(int id, Vector3 origin, Vector3 direction, int targetId)
    {
        var arrow = CreateArrow(new ArrowShotData { ShooterId = 1, TargetId = targetId,
            OriginX = origin.X, OriginY = origin.Y, OriginZ = origin.Z,
            DirectionX = direction.X, DirectionY = direction.Y, DirectionZ = direction.Z });
        if (arrow == null) return;
        arrow.Traveled = 2f;
        arrow.Started = clock;
        pending[id] = arrow;
        Add(arrow);
    }

    private void Add(Arrow arrow)
    {
        if (arrows.Count >= 128) arrows.RemoveAt(0);
        arrows.Add(arrow);
    }

    private Arrow CreateArrow(ArrowShotData shot)
    {
        var origin = new Vector3(shot.OriginX, shot.OriginY, shot.OriginZ);
        var direction = new Vector3(shot.DirectionX, shot.DirectionY, shot.DirectionZ);
        if (shot.ShooterId <= 0 || !float.IsFinite(origin.X) || !float.IsFinite(origin.Y) || !float.IsFinite(origin.Z) ||
            !float.IsFinite(direction.X) || !float.IsFinite(direction.Y) || !float.IsFinite(direction.Z) ||
            Math.Abs(origin.X) > 10_000_000 || Math.Abs(origin.Y) > 10_000_000 || Math.Abs(origin.Z) > 10_000_000 ||
            direction.LengthSquared() < 0.99f || direction.LengthSquared() > 1.01f) return null;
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
        var right = Vector3.Cross(direction, Vector3.Up);
        if (right.LengthSquared() < 0.0001f) right = Vector3.Cross(direction, Vector3.Forward);
        right.Normalize();
        var up = Vector3.Cross(right, direction);
        return new Arrow { Origin = origin, Direction = direction, VisualOffset = right * 0.35f - up * 0.2f, Distance = distance };
    }

    public override void Update(GameTime gameTime)
    {
        float delta = (float)gameTime.ElapsedGameTime.TotalSeconds;
        if (!float.IsFinite(delta) || delta <= 0) return;
        clock += delta;
        foreach (var (id, arrow) in pending.Where(entry => clock - entry.Value.Started >= 5).ToArray())
        {
            Console.Error.WriteLine("Shot prediction timed out.");
            pending.Remove(id);
            arrows.Remove(arrow);
        }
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
                var tail = arrow.Origin + arrow.Direction * start + arrow.VisualOffset * Math.Max(0, 1 - start / 8f);
                var tip = arrow.Origin + arrow.Direction * end + arrow.VisualOffset * Math.Max(0, 1 - end / 8f);
                if (scene.ItemRenderer != null && ModLoader.TryGetItem(CombatProtocol.Arrow, out var item))
                {
                    if (end <= start) continue;
                    var right = Vector3.Cross(arrow.Direction, Vector3.Up);
                    if (right.LengthSquared() < 0.0001f) right = Vector3.Cross(arrow.Direction, Vector3.Forward);
                    right.Normalize();
                    var up = Vector3.Cross(right, arrow.Direction);
                    var orientation = new Matrix(
                        right.X, right.Y, right.Z, 0,
                        arrow.Direction.X, arrow.Direction.Y, arrow.Direction.Z, 0,
                        up.X, up.Y, up.Z, 0,
                        tail.X, tail.Y, tail.Z, 1);
                    float scale = (end - start) / 0.93f;
                    float distance = Vector3.Distance(scene.Camera.Position, tail);
                    float minimumWidth = 5f * distance /
                        (GraphicsDevice.Viewport.Height * scene.Camera.Projection.M22);
                    float widthScale = Math.Clamp(minimumWidth / (0.045f * scale), 1f, 8f);
                    var pose = Matrix.CreateScale(widthScale, 1, widthScale) * orientation;
                    scene.ItemRenderer.DrawHeld(item, pose, scale,
                        scene.Camera.View, scene.Camera.Projection, Color.White);
                    continue;
                }
                var feather = Vector3.Normalize(arrow.VisualOffset) * 0.12f;
                var otherFeather = Vector3.Cross(arrow.Direction, feather);
                var shaftColor = new Color(124, 84, 48);
                var featherColor = new Color(234, 230, 215);
                VertexPositionColor[] vertices =
                [
                    new(tail, shaftColor), new(tip, featherColor),
                    new(tail - feather, featherColor), new(tail + feather, featherColor),
                    new(tail - otherFeather, featherColor), new(tail + otherFeather, featherColor)
                ];
                foreach (EffectPass pass in effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    GraphicsDevice.DrawUserPrimitives(PrimitiveType.LineList, vertices, 0, 3);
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