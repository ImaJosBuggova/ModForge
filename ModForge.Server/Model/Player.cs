using System.Numerics;

namespace ModForge.Server.Model;

public class Player
{
    public int Id { get; set; }

    public double PositionX { get; set; }
    public double PositionY { get; set; }
    public double PositionZ { get; set; }
    public double RotationX { get; set; }
    public double RotationY { get; set; }
    public int Health { get; set; } = 20;

    public string Username { get; set; } = "";

    public Vector3 GetChunkPosition(int chunkSize) => new
    (
        (float)Math.Floor(PositionX / chunkSize),
        (float)Math.Floor(PositionY / chunkSize),
        (float)Math.Floor(PositionZ / chunkSize)
    );
}