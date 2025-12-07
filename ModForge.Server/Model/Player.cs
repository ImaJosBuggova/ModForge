using System.Numerics;

namespace ModForge.Server.Model;

public class Player
{
    public int Id { get; set; }
    public Vector3 Position { get; set; }
    public string Username { get; set; } = "";

    public Vector3 GetChunkPosition(int chunkSize) => new
    (
        (float)Math.Floor(Position.X / chunkSize),
        (float)Math.Floor(Position.Y / chunkSize),
        (float)Math.Floor(Position.Z / chunkSize)
    );
}