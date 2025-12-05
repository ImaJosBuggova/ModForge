using Microsoft.Xna.Framework;
using ModForge.Client.BaseTypes;

namespace ModForge.Client;

public class Player(ModForge modForge) : Object3D(modForge)
{
    

    public Vector3 GetChunkPosition(int chunkSize) => new Vector3
    (
        (float)System.Math.Floor(Position.X / chunkSize),
        (float)System.Math.Floor(Position.Y / chunkSize),
        (float)System.Math.Floor(Position.Z / chunkSize)
    );

    
}