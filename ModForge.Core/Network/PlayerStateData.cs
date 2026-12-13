namespace ModForge.Core.Network;

public class PlayerStateData : NetworkData
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public PlayerTransformData Transform { get; set; } = new();
    public string HeldItemId { get; set; } = "";
}

public class PlayerIdData : NetworkData
{
    public int Id { get; set; }
}

public class PlayerHealthData : NetworkData
{
    public int Health { get; set; }
    public int MaxHealth { get; set; }
}
