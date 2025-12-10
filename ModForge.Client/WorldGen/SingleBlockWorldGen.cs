// using System.Collections.Generic;
// using Microsoft.Xna.Framework;
// using Microsoft.Xna.Framework.Graphics;
// using ModForge.Client.Blocks;

// namespace ModForge.Client.WorldGen;

// public class SingleBlockWorldGen : WorldGen
// {
//     int chunkSize = 16;

//     public override void CreateSaveData(string saveDir)
//     {
//         // TODO: Implement save data creation logic here
//     }

//     public override List<Block> GetChunkData(ModForge modForge, Vector3 chunkPosition)
//     {
//         var effect = new BasicEffect(modForge.GraphicsDevice)
//         {
//             VertexColorEnabled = true,
//             LightingEnabled = false
//         };

//         var result = new List<Block>();

//         for(int x = 0; x < chunkSize; x++)
//         {
//             for(int y = 0; y < chunkSize; y++)
//             {
//                 for(int z = 0; z < chunkSize; z++)
//                 {
//                     if ((chunkPosition.Y * chunkSize) + y == 0 && 
//                         (chunkPosition.X * chunkSize) + x == 0 && 
//                         (chunkPosition.Z * chunkSize) + z == 0)
//                     {
//                         var block = new BasicBlock(modForge) { Effect = effect, Position = new Vector3
//                         (
//                             (chunkPosition.X * chunkSize) + x,
//                             (chunkPosition.Y * chunkSize) + y,
//                             (chunkPosition.Z * chunkSize) + z
//                         )};
//                         block.Initialize();
//                         result.Add(block);
//                     }
//                 }
//             }
//         }

//         return result;
//     }
// }