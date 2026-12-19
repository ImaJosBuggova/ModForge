using System.Numerics;
using ModForge.Core.Network;
using ModForge.Server.Entities;

namespace ModForge.Server.Mods.Base;

public sealed class Sheep : Entity
{
    public override byte Kind => EntityProtocol.Sheep;
    public override string Name => "sheep";
    public override IReadOnlyList<Vector3> CollisionPoints =>
    [
        new(-0.15f, 0, -0.7f), new(-0.15f, 0, 0.35f), new(0.15f, 0, -0.7f), new(0.15f, 0, 0.35f)
    ];
}
