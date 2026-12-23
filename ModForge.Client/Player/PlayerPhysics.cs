using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using ModForge.Client.Blocks;
using ModForge.Client.World;
using ModForge.Client.Scenes;

namespace ModForge.Client.Entities;

public class PlayerPhysics(Player player) : GameObject(player)
{
    public new Player Parent => (Player)base.Parent;
    public GameScene Scene => (GameScene)Parent.Parent;

    private const float MaxCollisionStep = 0.1f;
    private const int CollisionRefinementSteps = 6;
    private readonly List<Block> collisionCandidates = [];
    float _verticalVelocity;

    const float Gravity = -30f;
    const float JumpVelocity = 10f;

    public bool IsGrounded { get; private set; }
    public bool JustLanded { get; private set; }

    public void Update(float delta) =>
        Update(delta, !Scene.IsPaused && Scene.InputManager.IsJustPressed("Jump"),
            !Scene.IsPaused && Scene.InputManager.IsPressed("Jump"));

    internal void Update(float delta, bool jumpPressed, bool jumpHeld)
    {
        bool wasGrounded = IsGrounded;
        bool swimming = TouchesFluid();
        _verticalVelocity += (swimming ? -5f : Gravity) * delta;
        if (swimming)
        {
            _verticalVelocity = Math.Max(_verticalVelocity, -3f);
            if (jumpHeld || jumpPressed)
                _verticalVelocity = 3f;
        }

        // Jump
        if (IsGrounded && jumpPressed)
        {
            _verticalVelocity = JumpVelocity;
            IsGrounded = false;
        }

        // Move vertically
        bool falling = _verticalVelocity <= 0;
        bool hit = MoveVertical(_verticalVelocity * delta);

        if (hit)
        {
            _verticalVelocity = 0f;
            IsGrounded = falling;
        }
        else
        {
            IsGrounded = false;
        }
        JustLanded = IsGrounded && !wasGrounded;
    }

    public void Reset()
    {
        _verticalVelocity = 0;
        IsGrounded = false;
        JustLanded = false;
    }

    private bool TouchesFluid()
    {
        var bounds = Parent.PlayerBounds;
        foreach (var chunk in Scene.ChunksIntersecting(bounds))
        {
            collisionCandidates.Clear();
            chunk.Octree.Query(bounds, collisionCandidates);
            if (collisionCandidates.Any(block => block.IsFluid && block.BoundingBox.Intersects(bounds))) return true;
        }
        return false;
    }

    bool MoveVertical(float deltaY)
    {
        return MoveWithCollisionSteps(new Vector3(0, deltaY, 0));
    }


    public void MoveHorizontal(Vector3 movement)
    {
        MoveWithCollision(new Vector3(movement.X, 0, movement.Z));
    }

    bool CheckGrounded()
    {
        var feet = new BoundingBox(
            Parent.PlayerBounds.Min + new Vector3(0, -0.05f, 0),
            Parent.PlayerBounds.Max + new Vector3(0, -0.05f, 0)
        );

        foreach (var chunk in Scene.ChunksIntersecting(feet))
        {
            collisionCandidates.Clear();
            chunk.Octree.Query(feet, collisionCandidates);
            if (collisionCandidates.Any(b => b.IsSolid && b.BoundingBox.Intersects(feet)))
                return true;
        }

        return false;
    }

    void MoveWithCollision(Vector3 movement)
    {
        TryMove(new Vector3(movement.X, 0, 0));
        TryMove(new Vector3(0, movement.Y, 0));
        TryMove(new Vector3(0, 0, movement.Z));
    }

    void TryMove(Vector3 delta)
    {
        var originalPos = Parent.Position;

        try
        {
            MoveWithCollisionSteps(delta);
        }
        catch
        {
            Parent.Position = originalPos;
        }
    }

    bool MoveWithCollisionSteps(Vector3 delta)
    {
        float distance = Math.Max(Math.Abs(delta.X), Math.Max(Math.Abs(delta.Y), Math.Abs(delta.Z)));
        int steps = Math.Max(1, (int)Math.Ceiling(distance / MaxCollisionStep));
        Vector3 step = delta / steps;

        for (int i = 0; i < steps; i++)
        {
            var lastValidPosition = Parent.Position;
            Parent.Position += step;
            if (!CollidesWithWorld()) continue;
            float validFraction = 0;
            float blockedFraction = 1;
            for (int refinement = 0; refinement < CollisionRefinementSteps; refinement++)
            {
                float fraction = (validFraction + blockedFraction) * 0.5f;
                Parent.Position = lastValidPosition + step * fraction;
                if (CollidesWithWorld()) blockedFraction = fraction;
                else validFraction = fraction;
            }
            Parent.Position = lastValidPosition + step * validFraction;
            return true;
        }

        return false;
    }

    bool CollidesWithWorld()
    {
        return CollidesAt(Parent.Position);
    }

    internal bool CanFollowServerPath(Vector3 from, Vector3 to)
    {
        var x = new Vector3(to.X, from.Y, from.Z);
        var z = new Vector3(to.X, from.Y, to.Z);
        return PathClear(from, x) && PathClear(x, z) && PathClear(z, to);
    }

    private bool PathClear(Vector3 from, Vector3 to)
    {
        int steps = Math.Max(1, (int)Math.Ceiling(Vector3.Distance(from, to) / MaxCollisionStep));
        for (int step = 1; step <= steps; step++)
            if (CollidesAt(Vector3.Lerp(from, to, (float)step / steps))) return false;
        return true;
    }

    private bool CollidesAt(Vector3 feet)
    {
        var bounds = new BoundingBox(feet + new Vector3(-0.3f, 0, -0.3f), feet + new Vector3(0.3f, 1.9f, 0.3f));
        // Unloaded or still-instantiating chunks have no blocks yet; treat them as solid so the server does not reject the path.
        if (!Scene.AreChunksReady(bounds)) return true;
        foreach (var chunk in Scene.ChunksIntersecting(bounds))
        {
            collisionCandidates.Clear();
            chunk.Octree.Query(bounds, collisionCandidates);
            foreach (var block in collisionCandidates)
                if (block.IsSolid && Overlaps(bounds, block.BoundingBox)) return true;
        }

        return false;
    }

    private static bool Overlaps(BoundingBox player, BoundingBox block)
    {
        const float epsilon = 0.0001f;
        return player.Min.X < block.Max.X - epsilon && player.Max.X > block.Min.X + epsilon &&
            player.Min.Y < block.Max.Y - epsilon && player.Max.Y > block.Min.Y + epsilon &&
            player.Min.Z < block.Max.Z - epsilon && player.Max.Z > block.Min.Z + epsilon;
    }
}
