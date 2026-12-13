using System.ComponentModel.DataAnnotations.Schema;
using ModForge.Core;

namespace ModForge.Server.Model;

public class Block
{
    private readonly Stat<int> health = new(20);

    public int Id { get; set; }

    public byte X { get; set; }

    public byte Y { get; set; }

    public byte Z { get; set; }

    public string Type { get; set; } = "";

    public bool Surface { get; set; }

    public bool Opaque { get; set; } = true;

    public int Health { get => health.Value; set => health.Value = value; }

    [NotMapped]
    public Stat<int> HealthStat => health;

    public virtual Chunk? Chunk { get; set; }
}