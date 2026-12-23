using System.Diagnostics;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client;
using ModForge.Client.Blocks;
using ModForge.Client.World;
using ModForge.Core.Network;

ModLoader.Mods.Add(typeof(ProbeBlock).Assembly);
using var game = new ModForge.Client.ModForge();
game.Components.Add(new ChunkCheck(game));
game.Run();

sealed class ChunkCheck(ModForge.Client.ModForge game) : GameComponent(game)
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public override void Update(GameTime time)
    {
        var parent = new GameObject(game);
        CheckAmbientOcclusion();
        SkyLightProbe.Run(game);
        AmbientOcclusionProbe.Run(game, time);
        BenchmarkChunkLoading(parent, time);
        int beforeCreation = ProbeBlock.Created;
        using (var deferred = new Chunk(parent, new ChunkData
        {
            Size = 16,
            TypeSet = [typeof(ProbeBlock).FullName],
            Blocks = Enumerable.Range(0, 300).Select(i => new BlockData
                { X = (byte)(i % 16), Y = (byte)(i / 256), Z = (byte)(i / 16 % 16) }).ToArray()
        }))
        {
            Check(ProbeBlock.Created == beforeCreation && !deferred.IsReady, "chunk created blocks before loading");
            deferred.ApplyUpdate(new(0, 0, 0, typeof(ProbeBlock).FullName, 7));
            deferred.Update(time);
            Check(ProbeBlock.Created - beforeCreation == 256 && !deferred.IsReady, "chunk loading did not respect per-update limit");
            deferred.Update(time);
            Check(ProbeBlock.Created - beforeCreation == 300 && deferred.IsReady &&
                deferred.OfType<ProbeBlock>().Single(block => block.Position == Vector3.Zero).Health.Value == 7,
                "deferred chunk loading lost a pending update");
        }
        BatchedProbeBlock.Faces.Clear();
        using (var coarse = new Chunk(parent, new ChunkData
        {
            Size = 16, LodCellSize = 2,
            TypeSet = [typeof(BatchedProbeBlock).FullName],
            Blocks = [new BlockData { X = 0, Y = 0, Z = 0 }, new BlockData { X = 2, Y = 0, Z = 0 }]
        }))
        {
            coarse.Update(time);
            Check(BatchedProbeBlock.Faces.Count == 10, "coarse cells did not cull their shared face");
            Check(!coarse.Octree.Raycast(new Ray(new Vector3(0.5f, 4, 0.5f), Vector3.Down), 10, out _, out _),
                "coarse visual cells entered collision or raycast geometry");
            var coarseQuery = new List<Block>();
            coarse.Octree.Query(new BoundingBox(new Vector3(-1), new Vector3(4)), coarseQuery);
            Check(coarseQuery.Count == 0, "coarse visual cells entered physics queries");
            coarse.ApplyUpdate(new(0, 0, 0, "", 0));
            Check(coarse.OfType<Block>().Count() == 2, "server block update corrupted a coarse snapshot");
        }

        var data = new ChunkData
        {
            Size = 16,
            TypeSet = [typeof(BatchedProbeBlock).FullName],
            Blocks = (from x in Enumerable.Range(0, 12)
                      from z in Enumerable.Range(0, 12)
                      select new BlockData { X = (byte)x, Y = 1, Z = (byte)z }).ToArray()
        };
        using var chunk = new Chunk(parent, data.Serialize());
        chunk.ApplyUpdate(new(4, 2, 4, typeof(ProbeBlock).FullName, 20));
        chunk.Update(time);
        var tree = chunk.Octree;
        var mesh = (ChunkMesh)typeof(Chunk).GetField("mesh", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(chunk)!;
        var flush = typeof(ChunkMesh).GetMethod("FlushChanges", BindingFlags.Instance | BindingFlags.NonPublic)!;
        void Flush() => flush.Invoke(mesh, null);
        var initialMeshCalls = BatchedProbeBlock.TextureCalls;
        Check(initialMeshCalls > 0 && chunk.OfType<ProbeBlock>().Count() == 1, "pending update or initial mesh");

        var placed = new BlockInteractionUpdate(8, 2, 8, typeof(ProbeBlock).FullName, 20);
        chunk.ApplyUpdate(placed);
        var newBlock = chunk.OfType<ProbeBlock>().Single(block => block.Position == new Vector3(8, 2, 8));
        Check(ReferenceEquals(tree, chunk.Octree), "placement rebuilt the octree");
        Check(BatchedProbeBlock.TextureCalls == initialMeshCalls, "non-batched placement rebuilt the mesh");
        Check(tree.Raycast(new Ray(new Vector3(8, 6, 8), Vector3.Down), 10, out var hit, out _) &&
              ReferenceEquals(hit, newBlock), "placed block not raycastable");
        var queried = new List<Block>();
        tree.Query(new BoundingBox(new Vector3(7.6f, 1.6f, 7.6f), new Vector3(8.4f, 2.4f, 8.4f)), queried);
        Check(queried.Contains(newBlock), "placed block absent from collision query");

        chunk.ApplyUpdate(placed with { Health = 10 });
        Check(ReferenceEquals(newBlock, chunk.OfType<ProbeBlock>().Single(block => block.Position == new Vector3(8, 2, 8))) &&
              newBlock.Health.Value == 10 && BatchedProbeBlock.TextureCalls == initialMeshCalls, "health update");
        chunk.ApplyUpdate(placed with { Type = "", Health = 0 });
        queried.Clear();
        tree.Query(new BoundingBox(new Vector3(7.6f, 1.6f, 7.6f), new Vector3(8.4f, 2.4f, 8.4f)), queried);
        Check(!queried.Contains(newBlock), "removed block remains in octree");

        chunk.ApplyUpdate(placed with { Type = typeof(BatchedProbeBlock).FullName });
        Check(BatchedProbeBlock.TextureCalls == initialMeshCalls, "mesh rebuilt before frame rendering");
        Flush();
        Check(ReferenceEquals(tree, chunk.Octree) && BatchedProbeBlock.TextureCalls > initialMeshCalls, "batched placement");
        int afterPlacement = BatchedProbeBlock.TextureCalls;
        chunk.ApplyUpdate(placed with { Type = typeof(ProbeBlock).FullName });
        Flush();
        Check(BatchedProbeBlock.TextureCalls > afterPlacement &&
              chunk.OfType<ProbeBlock>().Any(block => block.Position == new Vector3(8, 2, 8)), "batched replacement");

        var left = new BlockInteractionUpdate(7, 2, 3, typeof(BatchedProbeBlock).FullName, 20);
        var right = left with { X = 8 };
        chunk.ApplyUpdate(left);
        Flush();
        BatchedProbeBlock.Faces.Clear();
        chunk.ApplyUpdate(right);
        Flush();
        var callsForUpdate = BatchedProbeBlock.Faces.Count;
        Check(!BatchedProbeBlock.Faces.Any(face => face.position.Z >= 8), "unaffected mesh section rebuilt");
        Check(!BatchedProbeBlock.Faces.Contains((new Vector3(7, 2, 3), 3)), "cross-section shared face not culled");
        BatchedProbeBlock.Faces.Clear();
        using (var rebuiltMesh = new ChunkMesh(chunk))
            Check(BatchedProbeBlock.Faces.Count > callsForUpdate, "placement rebuilt the full mesh");
        var callsForFullMesh = BatchedProbeBlock.Faces.Count;
        BatchedProbeBlock.Faces.Clear();
        chunk.ApplyUpdate(right with { Type = "", Health = 0 });
        Flush();
        Check(BatchedProbeBlock.Faces.Contains((new Vector3(7, 2, 3), 3)), "cross-section face not restored");
        int callsForRemoval = BatchedProbeBlock.Faces.Count;
        BatchedProbeBlock.Faces.Clear();
        chunk.ApplyUpdate(right);
        chunk.ApplyUpdate(right with { Type = "", Health = 0 });
        Check(BatchedProbeBlock.Faces.Count == 0, "multiple updates rebuilt mesh before flush");
        Flush();
        Check(BatchedProbeBlock.Faces.Count == callsForRemoval, "multiple updates did not share section rebuild");
        Console.WriteLine($"Batched placement rebuilt {callsForUpdate} visible faces; full mesh has {callsForFullMesh}");

        var blocks = chunk.OfType<Block>().ToArray();
        var benchmarkBlock = blocks.OfType<ProbeBlock>().Single(block => block.Position == new Vector3(8, 2, 8));
        var stopwatch = Stopwatch.StartNew();
        for (int i = 0; i < 100; i++)
        {
            var rebuilt = new OctreeNode(tree.Bounds);
            foreach (var block in blocks) rebuilt.Insert(block);
        }
        var rebuildMs = stopwatch.Elapsed.TotalMilliseconds;
        stopwatch.Restart();
        for (int i = 0; i < 100; i++) { tree.Remove(benchmarkBlock); tree.Insert(benchmarkBlock); }
        Console.WriteLine($"Octree 100 full rebuilds: {rebuildMs:F1} ms; 100 incremental remove/inserts: {stopwatch.Elapsed.TotalMilliseconds:F1} ms");
        Console.WriteLine("chunk update probe passed");
        game.Exit();
    }

    private static void CheckAmbientOcclusion()
    {
        var method = typeof(ChunkMesh).GetMethod("OcclusionFactor", BindingFlags.Static | BindingFlags.NonPublic)!;
        float Factor(bool sideU, bool sideV, bool corner) =>
            (float)method.Invoke(null, [sideU, sideV, corner])!;
        Check(Factor(false, false, false) == 1f, "unoccluded corners should preserve the block tint");
        Check(Factor(true, false, false) < 1f, "a side occluder should darken a corner");
        Check(Factor(true, true, false) < Factor(true, false, false),
            "two occupied sides should produce stronger corner occlusion");
    }

    private static void BenchmarkChunkLoading(GameObject parent, GameTime time)
    {
        var data = new ChunkData
        {
            Size = 16,
            TypeSet = [typeof(BatchedProbeBlock).FullName],
            Blocks = (from x in Enumerable.Range(0, 16)
                      from z in Enumerable.Range(0, 16)
                      select new BlockData { X = (byte)x, Y = 1, Z = (byte)z }).ToArray()
        };
        var stopwatch = Stopwatch.StartNew();
        int bufferCount = 0;
        for (int i = 0; i < 20; i++)
        {
            using var chunk = new Chunk(parent, data);
            chunk.Update(time);
            var mesh = typeof(Chunk).GetField("mesh", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(chunk)!;
            var batches = (System.Collections.IDictionary)typeof(ChunkMesh)
                .GetField("batches", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(mesh)!;
            bufferCount += batches.Count;
        }
        Console.WriteLine($"20 surface chunks: {stopwatch.Elapsed.TotalMilliseconds:F1} ms, {bufferCount / 20} mesh sections per chunk");
        BatchedProbeBlock.Faces.Clear();
    }
}

public sealed class ProbeBlock : Block
{
    public static int Created;
    public ProbeBlock(GameObject parent) : base(parent) => Created++;
}

[ChunkBatched]
public sealed class BatchedProbeBlock(GameObject parent) : Block(parent), IChunkBatchedBlock
{
    private static Texture2D texture;
    public static int TextureCalls;
    public static readonly List<(Vector3 position, int face)> Faces = new();
    public Texture2D GetChunkTexture()
    {
        TextureCalls++;
        return texture ??= new Texture2D(GraphicsDevice, 1, 1);
    }
    public Texture2D GetChunkTexture(int face)
    {
        Faces.Add((Position, face));
        return GetChunkTexture();
    }
}
