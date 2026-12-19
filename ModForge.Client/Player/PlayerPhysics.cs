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
        Parent.Position += new Vector3(0, deltaY, 0);

        foreach (var chunk in Scene.OfType<Chunk>().Where(c => c.Octree.Bounds.Intersects(Parent.PlayerBounds)))
        {
            var blocks = new List<Block>();
            chunk.Octree.Query(Parent.PlayerBounds, blocks);

            if (blocks.Any(b => b.BoundingBox.Intersects(Parent.PlayerBounds)))
            {
                Parent.Position -= new Vector3(0, deltaY, 0);
                return true; // hit something
            }
        }

        return false;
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
            var blocks = new List<Block>();
            chunk.Octree.Query(feet, blocks);
            if (blocks.Any(b => b.BoundingBox.Intersects(feet)))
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
            Parent.Position += delta;

            foreach (var chunk in Scene.OfType<Chunk>().Where(c => c.Octree.Bounds.Intersects(Parent.PlayerBounds)))
            {
                var blocks = new List<Block>();
                chunk.Octree.Query(Parent.PlayerBounds, blocks);

                if (blocks.Any(b => b.BoundingBox.Intersects(Parent.PlayerBounds)))
                {
                    Parent.Position -= delta;
                    return;
                }
            }
        }
        catch
        {
            Parent.Position = originalPos;
        }
        
    }
}
