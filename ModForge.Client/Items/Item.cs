using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;

namespace ModForge.Client.Items;

public abstract class Item
{
    public abstract string Id { get; }
    public abstract string Name { get; }
    public abstract string Icon { get; }
    public abstract Color Color { get; }
    public abstract void Use(GameScene scene);
    public virtual int MaxDurability => 0;
    public virtual int PredictMiningDamage(Block block) => 1;
    // Block type rendered as this item; null for non-block items.
    public virtual Type BlockType => null;
    // Parts of the held 3D model; the origin is at the grip and the model points up the Y axis.
    public virtual IReadOnlyList<ItemPart> Model => [new(new(0.3f, 0.3f, 0.06f), new(0, 0.15f, 0), Color, 0)];
    public virtual Matrix HeldRotation => Matrix.Identity;
}

public readonly record struct ItemPart(Vector3 Scale, Vector3 Offset, Color Color, float RotationZ = 0f)
{
    public Texture2D Texture { get; init; }
}
