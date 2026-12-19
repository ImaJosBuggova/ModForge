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

    public void Update(float delta)
    {
        bool wasGrounded = IsGrounded;
        // Apply gravity
        _verticalVelocity += Gravity * delta;

        // Jump
        if (!Scene.IsPaused && IsGrounded && Scene.InputManager.IsJustPressed("Jump"))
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

        foreach (var chunk in Scene.OfType<Chunk>().Where(c => c.Octree.Bounds.Intersects(feet)))
        {
            collisionCandidates.Clear();
            chunk.Octree.Query(feet, collisionCandidates);
            if (collisionCandidates.Any(b => b.BoundingBox.Intersects(feet)))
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
        var bounds = Parent.PlayerBounds;
        foreach (var item in Scene)
        {
            if (item is not Chunk chunk || !chunk.Octree.Bounds.Intersects(bounds)) continue;
            collisionCandidates.Clear();
            chunk.Octree.Query(bounds, collisionCandidates);
            foreach (var block in collisionCandidates)
                if (block.BoundingBox.Intersects(bounds)) return true;
        }

        return false;
    }
}
