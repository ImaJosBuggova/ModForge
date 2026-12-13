namespace ModForge.Core.Network;

public class MovementCorrectionData : NetworkData
{
    public int Id { get; set; }
    public PlayerTransformData Transform { get; set; } = new();
}
