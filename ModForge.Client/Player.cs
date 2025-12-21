using Microsoft.Xna.Framework;
using ModForge.Client.Scenes;

namespace ModForge.Client;

public class Player(Scene scene) : Object3D(scene)
{
    

    public Vector3 GetChunkPosition(int chunkSize) => new Vector3
    (
        (float)System.Math.Floor(Position.X / chunkSize),
        (float)System.Math.Floor(Position.Y / chunkSize),
        (float)System.Math.Floor(Position.Z / chunkSize)
    );

    
}