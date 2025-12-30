namespace ModForge.Core.Network;

public class ChunkRequestData : NetworkData
{
    public byte X { get; set; }
    public byte Y { get; set; }
    public byte Z { get; set; }
}

public class ChunkData : NetworkData
{
    public string[] TypeSet { get; set; } = [];
    public byte X { get; set; }
    public byte Y { get; set; }
    public byte Z { get; set; }
    public byte Size { get; set; }
    public BlockData[] Blocks { get; set; } = [];

    // byte GetTypeId(string type)
    // {
    //     var id = TypeSet.ToList().IndexOf(type); // :$

    //     if(id == -1)
    //     {
            
    //     }
    //     else
    //     {
    //         id = (byte)TypeSet.Count;
    //     }
    //     // if (!TypeSet.TryGetValue(type, out var id))
    //     // {
    //     //     id = (byte)typeList.Count;
    //     //     typeSet[type] = id;
    //     //     typeList.Add(type);
    //     // }
    //     // return id;
    // }
}   