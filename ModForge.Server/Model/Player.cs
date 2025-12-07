using System.Numerics;

namespace ModForge.Server.Model;

public class Player
{
    public int Id { get; set; }
    public Vector3 Position { get; set; }
    public string Username { get; set; }
}