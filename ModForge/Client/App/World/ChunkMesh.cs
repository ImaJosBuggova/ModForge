using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Core;

namespace ModForge.Client.App.World;

public sealed class ChunkMesh : IDisposable
{
    internal readonly struct TerrainVertex(Vector3 position, Color color, Vector2 textureCoordinate,
        Vector4 lightPositionRadius, Vector4 lightColorSky, Vector3 skyColor = default) : IVertexType
    {
        private readonly Vector3 position = position;
        private readonly Color color = color;
        private readonly Vector2 textureCoordinate = textureCoordinate;
        private readonly Vector4 lightPositionRadius = lightPositionRadius;
        private readonly Vector4 lightColorSky = lightColorSky;
        private readonly Vector3 skyColor = skyColor;
        private static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Color, VertexElementUsage.Color, 0),
            new VertexElement(16, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(24, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1),
            new VertexElement(40, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 2),
            new VertexElement(56, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 3));
        VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private static readonly VertexPositionTexture[] Cube =
    [
        new(new(-0.5f,-0.5f, 0.5f), new(0,1)), new(new(0.5f,-0.5f, 0.5f), new(1,1)),
        new(new(0.5f, 0.5f, 0.5f), new(1,0)), new(new(-0.5f, 0.5f, 0.5f), new(0,0)),
        new(new(-0.5f,-0.5f,-0.5f), new(1,1)), new(new(0.5f,-0.5f,-0.5f), new(0,1)),
        new(new(0.5f, 0.5f,-0.5f), new(0,0)), new(new(-0.5f, 0.5f,-0.5f), new(1,0)),
        new(new(-0.5f, 0.5f, 0.5f), new(0,1)), new(new(0.5f, 0.5f, 0.5f), new(1,1)),
        new(new(0.5f, 0.5f,-0.5f), new(1,0)), new(new(-0.5f, 0.5f,-0.5f), new(0,0)),
        new(new(-0.5f,-0.5f, 0.5f), new(0,0)), new(new(0.5f,-0.5f, 0.5f), new(1,0)),
        new(new(0.5f,-0.5f,-0.5f), new(1,1)), new(new(-0.5f,-0.5f,-0.5f), new(0,1)),
        new(new(-0.5f,-0.5f, 0.5f), new(1,1)), new(new(-0.5f, 0.5f, 0.5f), new(1,0)),
        new(new(-0.5f, 0.5f,-0.5f), new(0,0)), new(new(-0.5f,-0.5f,-0.5f), new(0,1)),
        new(new(0.5f,-0.5f, 0.5f), new(0,1)), new(new(0.5f, 0.5f, 0.5f), new(0,0)),
        new(new(0.5f, 0.5f,-0.5f), new(1,0)), new(new(0.5f,-0.5f,-0.5f), new(1,1))
    ];
    private static readonly int[] Indices =
    [
        2,1,0,3,2,0, 4,5,6,4,6,7, 18,17,16,19,18,16,
        20,21,22,20,22,23, 10,9,8,11,10,8, 12,13,14,12,14,15
    ];
    private static readonly (int x, int y, int z)[] Neighbors =
    [ (0,0,1), (0,0,-1), (-1,0,0), (1,0,0), (0,1,0), (0,-1,0) ];
    private static readonly ((int x, int y, int z) U, (int x, int y, int z) V)[] FaceAxes =
    [
        ((1,0,0), (0,1,0)), ((1,0,0), (0,1,0)),
        ((0,1,0), (0,0,1)), ((0,1,0), (0,0,1)),
        ((1,0,0), (0,0,1)), ((1,0,0), (0,0,1))
    ];
    private static readonly int[] FaceVertexOffsets = [0, 4, 16, 20, 8, 12];
    private static readonly int[] PlantIndices = [0, 1, 2, 0, 2, 3, 2, 1, 0, 3, 2, 0];
    private static readonly Vector2[] PlantUv = [new(0, 1), new(1, 1), new(1, 0), new(0, 0)];
    internal static readonly VertexPositionTexture[][] BlockFaces = CreateBlockFaces();
    internal static readonly VertexPositionTexture[] PlantVertices = CreatePlantVertices();

    private static VertexPositionTexture[][] CreateBlockFaces()
    {
        var faces = new VertexPositionTexture[6][];
        for (int face = 0; face < faces.Length; face++)
        {
            faces[face] = new VertexPositionTexture[6];
            for (int i = 0; i < 6; i++) faces[face][i] = Cube[Indices[face * 6 + i]];
        }
        return faces;
    }

    private static VertexPositionTexture[] CreatePlantVertices()
    {
        var vertices = new List<VertexPositionTexture>(24);
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3[] corners = [a, b, c, d];
            foreach (int i in PlantIndices) vertices.Add(new(corners[i], PlantUv[i]));
        }
        Quad(new(-0.5f, -0.5f, -0.5f), new(0.5f, -0.5f, 0.5f),
            new(0.5f, 0.5f, 0.5f), new(-0.5f, 0.5f, -0.5f));
        Quad(new(-0.5f, -0.5f, 0.5f), new(0.5f, -0.5f, -0.5f),
            new(0.5f, 0.5f, -0.5f), new(-0.5f, 0.5f, 0.5f));
        return vertices.ToArray();
    }
    private const float AmbientOcclusionStep = 0.15f;
    private const int SectionSize = 8;
    private readonly Chunk chunk;
    private readonly Dictionary<(int, int, int), List<Block>> sections = new();
    private readonly Dictionary<(int, int, int), Block> occupied = new();
    private readonly Dictionary<(int, int, int), List<(Texture2D texture, VertexBuffer buffer, int count, bool transparent)>> batches = new();
    private readonly HashSet<(int, int, int)> dirtySections = new();
    private readonly HashSet<(int, int, int)> prioritySections = new();
    private (int, int, int)? directlyChangedSection;
    private readonly Dictionary<Texture2D, IAnimatedChunkBatchedBlock> animatedTextures = new();
    private readonly HashSet<Texture2D> cutoutTextures = new();
    private readonly HashSet<(int, int, int)> sectionsWithLocalLight = new();
    private readonly ConcurrentDictionary<(int x, int y, int z), ClientLighting.Sample> lightCache = new();

    // Face -1 marks blocks with a single texture (plants and custom geometry).
    private readonly record struct Face(Block Block, int Index, int Start, int Count);
    private sealed record Geometry(List<TerrainVertex> Vertices, List<Face> Faces, bool HasLocalLight);

    public ChunkMesh(Chunk chunk)
    {
        this.chunk = chunk;
        foreach (var block in chunk.OfType<Block>()
            .Where(block => block is IChunkBatchedBlock && block.GetType().IsDefined(typeof(ChunkBatchedAttribute), false)))
            AddBlock(block);
        Rebuild(sections.Keys.Select(section => (this, section)).ToList());
    }

    // Vertices are generated on worker threads while this thread waits, so the world cannot change
    // underneath them. Textures and GPU buffers are only touched on the calling (graphics) thread.
    internal static void Rebuild(IReadOnlyList<(ChunkMesh mesh, (int, int, int) section)> jobs)
    {
        var geometry = new Geometry[jobs.Count];
        if (jobs.Count == 1) geometry[0] = jobs[0].mesh.Generate(jobs[0].section);
        else Parallel.For(0, jobs.Count, i => geometry[i] = jobs[i].mesh.Generate(jobs[i].section));
        for (int i = 0; i < jobs.Count; i++) jobs[i].mesh.Upload(jobs[i].section, geometry[i]);
    }

    private static (int, int, int) Position(Block block) =>
        ((int)block.Position.X, (int)block.Position.Y, (int)block.Position.Z);

    private (int, int, int) Section((int x, int y, int z) position) =>
        ((int)Math.Floor((position.x - chunk.Octree.Bounds.Min.X) / SectionSize),
         (int)Math.Floor((position.y - chunk.Octree.Bounds.Min.Y) / SectionSize),
         (int)Math.Floor((position.z - chunk.Octree.Bounds.Min.Z) / SectionSize));

    private void AddBlock(Block block)
    {
        var position = Position(block);
        var section = Section(position);
        if (!sections.TryGetValue(section, out var blocks)) sections[section] = blocks = new();
        blocks.Add(block);
        occupied[position] = block;
    }

    private void RemoveBlock(Block block)
    {
        var position = Position(block);
        var section = Section(position);
        if (sections.TryGetValue(section, out var blocks) && blocks.Remove(block))
        {
            if (blocks.Count == 0) sections.Remove(section);
            occupied.Remove(position);
        }
    }

    internal void ApplyChange(Block removed, Block added)
    {
        lightCache.Clear();
        bool changesNeighbors = ChangesNeighborGeometry(removed) || ChangesNeighborGeometry(added);
        void Mark(Block block)
        {
            if (block == null) return;
            var (x, y, z) = Position(block);
            if (!changesNeighbors)
            {
                MarkPriority(Section((x, y, z)));
                return;
            }
            MarkPriority(Section((x, y, z)));
            // Face corners sample a 3x3x3 neighborhood, including diagonals.
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            for (int dz = -1; dz <= 1; dz++)
                MarkPriority(Section((x + dx, y + dy, z + dz)));
        }
        if (removed != null) RemoveBlock(removed);
        if (added != null) AddBlock(added);
        Mark(removed);
        Mark(added);
        if (added != null || removed != null)
            directlyChangedSection = Section(Position(added ?? removed));
        QueueRefresh(true, true);
    }

    internal static bool ChangesNeighborGeometry(Block block) =>
        block != null && (!block.IsTransparent || block.IsFluid);

    internal void FlushChanges()
    {
        Rebuild(dirtySections.Select(section => (this, section)).ToList());
        dirtySections.Clear();
        prioritySections.Clear();
        directlyChangedSection = null;
    }

    // The caller must pass the returned section to Rebuild.
    internal bool TakeDirtySection(out (int, int, int) section, out bool more, out bool hasPriority)
    {
        section = default;
        more = hasPriority = false;
        if (dirtySections.Count == 0) return false;
        if (directlyChangedSection is { } direct && prioritySections.Contains(direct))
            section = direct;
        else
        {
            var candidates = prioritySections.Count > 0 ? prioritySections : dirtySections;
            using var iterator = candidates.GetEnumerator();
            iterator.MoveNext();
            section = iterator.Current;
        }
        dirtySections.Remove(section);
        prioritySections.Remove(section);
        if (directlyChangedSection == section) directlyChangedSection = null;
        hasPriority = prioritySections.Count > 0;
        more = dirtySections.Count > 0;
        return true;
    }

    private void MarkPriority((int, int, int) section)
    {
        if (!sections.ContainsKey(section) && !batches.ContainsKey(section)) return;
        dirtySections.Add(section);
        prioritySections.Add(section);
    }

    private void QueueRefresh(bool priority = false, bool directlyChanged = false)
    {
        if (dirtySections.Count > 0 && chunk.Parent is GameScene scene)
            scene.QueueDirtyMesh(chunk, priority, directlyChanged);
    }

    internal void InvalidateBoundary(int dx, int dy, int dz)
    {
        lightCache.Clear();
        int last = ((int)chunk.Octree.Bounds.Size().X - 1) / SectionSize;
        foreach (var section in sections.Keys)
            if ((dx == 0 || section.Item1 == (dx < 0 ? 0 : last)) &&
                (dy == 0 || section.Item2 == (dy < 0 ? 0 : last)) &&
                (dz == 0 || section.Item3 == (dz < 0 ? 0 : last)))
                dirtySections.Add(section);
        QueueRefresh();
    }

    internal void InvalidatePosition((int x, int y, int z) position)
    {
        lightCache.Clear();
        MarkPriority(Section(position));
        QueueRefresh(true);
    }

    internal void InvalidateLighting(Vector3? priorityPosition = null)
    {
        lightCache.Clear();
        foreach (var section in sections.Keys) dirtySections.Add(section);
        if (priorityPosition is { } position)
        {
            foreach (var section in sections.Keys)
            {
                var min = chunk.Octree.Bounds.Min + new Vector3(section.Item1, section.Item2, section.Item3) * SectionSize;
                var max = min + new Vector3(SectionSize);
                if (Vector3.DistanceSquared(position, Vector3.Clamp(position, min, max)) <= 16 * 16)
                    prioritySections.Add(section);
            }
        }
        QueueRefresh(prioritySections.Count > 0);
    }

    internal IEnumerable<(int, int, int)> LightingSections => sections.Keys;
    internal void InvalidateLightingSection((int, int, int) section)
    {
        lightCache.Clear();
        dirtySections.Add(section);
        QueueRefresh();
    }

    private Geometry Generate((int, int, int) section)
    {
        if (!sections.TryGetValue(section, out var blocks)) return null;
        if (chunk.IsCoarseLod) return GenerateCoarse(blocks);
        var scene = chunk.Parent as GameScene;
        var vertices = new List<TerrainVertex>();
        var faces = new List<Face>();
        bool hasLocalLight = false;
        var chunkMin = chunk.Octree.Bounds.Min;
        var chunkKey = ((int)Math.Floor(chunkMin.X / WorldSettings.ChunkSize),
            (int)Math.Floor(chunkMin.Y / WorldSettings.ChunkSize),
            (int)Math.Floor(chunkMin.Z / WorldSettings.ChunkSize));
        int sampleSize = scene?.LightingSampleSize(chunkKey) ?? 1;
        int heightSize = sampleSize == WorldSettings.ChunkSize ? sampleSize : Math.Max(1, sampleSize / 2);
        int Cell(float coordinate, float origin, int size) =>
            Math.Clamp((int)MathF.Floor(coordinate - origin), 0, WorldSettings.ChunkSize - 1) / size;
        ClientLighting.Sample Sample(Vector3 position)
        {
            var key = sampleSize == 1
                ? ((int)position.X, (int)position.Y, (int)position.Z)
                : (Cell(position.X, chunkMin.X, sampleSize), Cell(position.Y, chunkMin.Y, heightSize),
                    Cell(position.Z, chunkMin.Z, sampleSize));
            if (!lightCache.TryGetValue(key, out var light))
                lightCache[key] = light = scene?.MeshLightSampleAt(position) ??
                    new ClientLighting.Sample(Color.White, Vector3.Zero, Vector3.Zero, 0f, 1f);
            if (light.SourceColor != Vector3.Zero) hasLocalLight = true;
            return light;
        }
        Color Lit(Color tint, Vector3 position) =>
            new(tint.ToVector3() * Sample(position).Illumination.ToVector3()) { A = tint.A };
        Span<Color> faceColors = stackalloc Color[4];
        Span<Vector3> skyColors = stackalloc Vector3[4];
        Span<float> fluidCorners = stackalloc float[4];
        foreach (var block in blocks)
        {
            var position = block.Position;
            var tint = block.ChunkTint;
            if (block is ICustomChunkBlock or ICrossedPlantBlock)
            {
                int start = vertices.Count;
                var color = Lit(tint, position);
                var local = Sample(position);
                foreach (var vertex in block is ICustomChunkBlock custom ? custom.GetChunkVertices() : PlantVertices)
                    vertices.Add(new TerrainVertex(position + vertex.Position, color, vertex.TextureCoordinate,
                        new Vector4(local.SourcePosition, local.SourceRadius), new Vector4(local.SourceColor, local.SkyVisibility),
                        tint.ToVector3() * local.SkyVisibility));
                faces.Add(new(block, -1, start, vertices.Count - start));
                continue;
            }
            bool fluidAbove = block.IsFluid && SameFluid(block,
                GetBlock(((int)position.X, (int)position.Y + 1, (int)position.Z), scene));
            if (block.IsFluid)
                for (int corner = 0; corner < 4; corner++)
                    fluidCorners[corner] = fluidAbove ? 1f : FluidCornerHeight(block, (int)position.X, (int)position.Y, (int)position.Z,
                        (corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, scene);
            (float x, float z) direction = (0, 0);
            if (block is IFluidBlock fluid && fluid.FlowLevel > 0)
            {
                int? Level(int dx, int dz)
                {
                    var other = GetBlock(((int)position.X + dx, (int)position.Y, (int)position.Z + dz), scene);
                    return SameFluid(block, other) && other is IFluidBlock adjacentFluid ? adjacentFluid.FlowLevel : null;
                }
                direction = FluidFlow.Direction(fluid.FlowLevel, Level(-1, 0), Level(1, 0), Level(0, -1), Level(0, 1));
            }
            for (int face = 0; face < Neighbors.Length; face++)
            {
                var neighbor = Neighbors[face];
                var neighborPosition = ((int)position.X + neighbor.x, (int)position.Y + neighbor.y, (int)position.Z + neighbor.z);
                var adjacent = GetBlock(neighborPosition, scene);
                if (adjacent != null)
                {
                    if (!adjacent.IsTransparent && !(block.IsFluid && face == 4 && !fluidAbove)) continue;
                    if (block.IsFluid && SameFluid(block, adjacent)) continue;
                }
                faces.Add(new(block, face, vertices.Count, 6));
                var neighborPoint = new Vector3(neighborPosition.Item1, neighborPosition.Item2, neighborPosition.Item3);
                var litTint = Lit(tint, neighborPoint);
                var localLight = Sample(neighborPoint);
                for (int corner = 0; corner < 4; corner++)
                {
                    var cubeCorner = Cube[FaceVertexOffsets[face] + corner].Position;
                    var (u, v) = FaceAxes[face];
                    int uSign = u.x != 0 ? (cubeCorner.X > 0 ? 1 : -1) :
                        u.y != 0 ? (cubeCorner.Y > 0 ? 1 : -1) : (cubeCorner.Z > 0 ? 1 : -1);
                    int vSign = v.x != 0 ? (cubeCorner.X > 0 ? 1 : -1) :
                        v.y != 0 ? (cubeCorner.Y > 0 ? 1 : -1) : (cubeCorner.Z > 0 ? 1 : -1);
                    var sideU = (neighborPosition.Item1 + u.x * uSign, neighborPosition.Item2 + u.y * uSign,
                        neighborPosition.Item3 + u.z * uSign);
                    var sideV = (neighborPosition.Item1 + v.x * vSign, neighborPosition.Item2 + v.y * vSign,
                        neighborPosition.Item3 + v.z * vSign);
                    var diagonal = (sideU.Item1 + v.x * vSign, sideU.Item2 + v.y * vSign, sideU.Item3 + v.z * vSign);
                    bool blockedU = GetBlock(sideU, scene) is { IsTransparent: false };
                    bool blockedV = GetBlock(sideV, scene) is { IsTransparent: false };
                    Vector3 SampleColor((int x, int y, int z) point) =>
                        Lit(tint, new Vector3(point.x, point.y, point.z)).ToVector3();
                    var baseLight = litTint.ToVector3();
                    var smoothLight = (baseLight + (blockedU ? baseLight : SampleColor(sideU)) +
                        (blockedV ? baseLight : SampleColor(sideV)) +
                        (blockedU || blockedV || GetBlock(diagonal, scene) is { IsTransparent: false }
                            ? baseLight : SampleColor(diagonal))) * 0.25f;
                    float baseSky = localLight.SkyVisibility;
                    float Sky((int x, int y, int z) point) =>
                        Sample(new Vector3(point.x, point.y, point.z)).SkyVisibility;
                    float smoothSky = (baseSky + (blockedU ? baseSky : Sky(sideU)) +
                        (blockedV ? baseSky : Sky(sideV)) +
                        (blockedU || blockedV || GetBlock(diagonal, scene) is { IsTransparent: false }
                            ? baseSky : Sky(diagonal))) * 0.25f;
                    float occlusion = GameSettings.Current.AmbientOcclusion && block.IsSolid && !block.IsFluid &&
                        (!block.IsTransparent || block.IsCutout)
                        ? FaceOcclusion(position, face, cubeCorner, scene)
                        : 1f;
                    faceColors[corner] = Shade(new Color(smoothLight) { A = tint.A }, occlusion);
                    skyColors[corner] = tint.ToVector3() * (smoothSky * occlusion);
                }
                for (int index = 0; index < 6; index++)
                {
                    int cubeIndex = Indices[face * 6 + index];
                    var vertex = Cube[cubeIndex];
                    if (block.IsFluid)
                    {
                        if (vertex.Position.Y > 0f)
                        {
                            int corner = (vertex.Position.X > 0f ? 1 : 0) | (vertex.Position.Z > 0f ? 2 : 0);
                            vertex.Position.Y = fluidCorners[corner] - 0.5f;
                        }
                        if (face == 4 && (direction.x != 0f || direction.z != 0f))
                            vertex.TextureCoordinate = FluidTextureCoordinate(vertex.TextureCoordinate, direction);
                    }
                    vertices.Add(new TerrainVertex(vertex.Position + position,
                        faceColors[cubeIndex - FaceVertexOffsets[face]], vertex.TextureCoordinate,
                        new Vector4(localLight.SourcePosition, localLight.SourceRadius),
                        new Vector4(localLight.SourceColor, localLight.SkyVisibility),
                        skyColors[cubeIndex - FaceVertexOffsets[face]]));
                }
            }
        }
        return new(vertices, faces, hasLocalLight);
    }

    internal void RebuildAll() => Rebuild(sections.Keys.Select(section => (this, section)).ToList());

    private Geometry GenerateCoarse(List<Block> blocks)
    {
        int cellSize = chunk.LodCellSize;
        var scene = chunk.Parent as GameScene;
        var vertices = new List<TerrainVertex>(blocks.Count * 36);
        var faces = new List<Face>(blocks.Count * 6);
        bool hasLocalLight = false;
        foreach (var block in blocks)
        {
            var position = block.Position;
            var key = Position(block);
            var light = scene?.MeshLightSampleAt(position) ??
                new ClientLighting.Sample(Color.White, Vector3.Zero, Vector3.Zero, 0f, 1f);
            hasLocalLight |= light.SourceColor != Vector3.Zero;
            var tint = block.ChunkTint;
            var color = new Color(tint.ToVector3() * light.Illumination.ToVector3()) { A = tint.A };
            var skyColor = tint.ToVector3() * light.SkyVisibility;
            for (int face = 0; face < Neighbors.Length; face++)
            {
                var adjacentKey = (key.Item1 + Neighbors[face].x * cellSize,
                    key.Item2 + Neighbors[face].y * cellSize, key.Item3 + Neighbors[face].z * cellSize);
                if (occupied.ContainsKey(adjacentKey)) continue;
                faces.Add(new(block, face, vertices.Count, 6));
                for (int index = 0; index < 6; index++)
                {
                    var vertex = Cube[Indices[face * 6 + index]];
                    vertices.Add(new TerrainVertex(position + vertex.Position * cellSize, color,
                        vertex.TextureCoordinate, new Vector4(light.SourcePosition, light.SourceRadius),
                        new Vector4(light.SourceColor, light.SkyVisibility), skyColor));
                }
            }
        }
        return new(vertices, faces, hasLocalLight);
    }

    private void Upload((int, int, int) section, Geometry geometry)
    {
        sectionsWithLocalLight.Remove(section);
        if (batches.Remove(section, out var oldBatches))
            foreach (var (_, buffer, _, _) in oldBatches) buffer.Dispose();
        if (geometry == null) return;
        if (geometry.HasLocalLight) sectionsWithLocalLight.Add(section);
        var vertices = new Dictionary<(Texture2D texture, bool transparent), List<TerrainVertex>>();
        var source = CollectionsMarshal.AsSpan(geometry.Vertices);
        foreach (var (block, face, start, count) in geometry.Faces)
        {
            var textured = (IChunkBatchedBlock)block;
            var texture = face < 0 ? textured.GetChunkTexture() : textured.GetChunkTexture(face);
            if (face < 0 || block.IsCutout) cutoutTextures.Add(texture);
            if (face >= 0 && block is IAnimatedChunkBatchedBlock animated) animatedTextures[texture] = animated;
            var key = (texture, face >= 0 && block.IsTransparent && !block.IsCutout);
            if (!vertices.TryGetValue(key, out var list)) vertices[key] = list = new();
            list.AddRange(source.Slice(start, count));
        }
        var sectionBatches = new List<(Texture2D texture, VertexBuffer buffer, int count, bool transparent)>();
        foreach (var ((texture, transparent), batch) in vertices)
        {
            if (batch.Count == 0) continue;
            var buffer = new VertexBuffer(chunk.GraphicsDevice, typeof(TerrainVertex), batch.Count, BufferUsage.WriteOnly);
            buffer.SetData(batch.ToArray());
            sectionBatches.Add((texture, buffer, batch.Count, transparent));
        }
        if (sectionBatches.Count > 0) batches.Add(section, sectionBatches);
    }

    private static bool SameFluid(Block block, Block other) =>
        other?.IsFluid == true &&
        (block is IFluidBlock fluid && other is IFluidBlock otherFluid
            ? fluid.FluidId == otherFluid.FluidId
            : block is not IFluidBlock && other is not IFluidBlock);

    private static float FluidHeight(Block block, bool covered) => covered ? 1f :
        block is IFluidBlock fluid ? FluidFlow.SurfaceHeight(fluid.FlowLevel, fluid.MaxFlowLevel) : 0.875f;

    private float FluidCornerHeight(Block fluid, int x, int y, int z, int dx, int dz, GameScene scene)
    {
        float height = 0f;
        int count = 0;
        int minX = x + Math.Min(dx, 0);
        int minZ = z + Math.Min(dz, 0);
        for (int ix = 0; ix <= 1; ix++)
        for (int iz = 0; iz <= 1; iz++)
        {
            var position = (minX + ix, y, minZ + iz);
            var neighbor = GetBlock(position, scene);
            if (!SameFluid(fluid, neighbor)) continue;
            if (SameFluid(fluid, GetBlock((position.Item1, y + 1, position.Item3), scene))) return 1f;
            height += FluidHeight(neighbor, false);
            count++;
        }
        return count == 0 ? FluidHeight(fluid, false) : height / count;
    }

    private static Vector2 FluidTextureCoordinate(Vector2 coordinate, (float x, float z) direction)
    {
        float u = coordinate.X - 0.5f;
        float v = coordinate.Y - 0.5f;
        return new Vector2(u * direction.z - v * direction.x + 0.5f,
            u * direction.x + v * direction.z + 0.5f);
    }

    private Block GetBlock((int x, int y, int z) position, GameScene scene)
    {
        if (occupied.TryGetValue(position, out var block)) return block;
        var bounds = chunk.Octree.Bounds;
        if (position.x >= bounds.Min.X && position.x < bounds.Max.X &&
            position.y >= bounds.Min.Y && position.y < bounds.Max.Y &&
            position.z >= bounds.Min.Z && position.z < bounds.Max.Z)
            return chunk.GetBlock(position);
        return scene?.GetChunkBlock(position);
    }

    private float FaceOcclusion(Vector3 blockPosition, int face, Vector3 corner, GameScene scene)
    {
        var (nx, ny, nz) = Neighbors[face];
        var (u, v) = FaceAxes[face];
        int uSign = u.x != 0 ? (corner.X > 0 ? 1 : -1) :
            u.y != 0 ? (corner.Y > 0 ? 1 : -1) : (corner.Z > 0 ? 1 : -1);
        int vSign = v.x != 0 ? (corner.X > 0 ? 1 : -1) :
            v.y != 0 ? (corner.Y > 0 ? 1 : -1) : (corner.Z > 0 ? 1 : -1);
        int x = (int)blockPosition.X;
        int y = (int)blockPosition.Y;
        int z = (int)blockPosition.Z;
        bool sideU = Occludes((x + nx + u.x * uSign, y + ny + u.y * uSign, z + nz + u.z * uSign), scene);
        bool sideV = Occludes((x + nx + v.x * vSign, y + ny + v.y * vSign, z + nz + v.z * vSign), scene);
        bool cornerBlock = Occludes((x + nx + u.x * uSign + v.x * vSign,
            y + ny + u.y * uSign + v.y * vSign, z + nz + u.z * uSign + v.z * vSign), scene);
        return OcclusionFactor(sideU, sideV, cornerBlock);
    }

    private static float OcclusionFactor(bool sideU, bool sideV, bool cornerBlock)
    {
        int level = sideU && sideV ? 3 : (sideU ? 1 : 0) + (sideV ? 1 : 0) + (cornerBlock ? 1 : 0);
        return 1f - level * AmbientOcclusionStep;
    }

    private bool Occludes((int x, int y, int z) position, GameScene scene)
    {
        var block = GetBlock(position, scene);
        return block != null && block.IsSolid && !block.IsTransparent;
    }

    private static Color Shade(Color tint, float brightness) => new(
        (byte)(tint.R * brightness),
        (byte)(tint.G * brightness),
        (byte)(tint.B * brightness),
        tint.A);

    internal void DrawShadow(Effect effect, GameTime gameTime)
    {
        if (chunk.LocallyUpdating)
            foreach (var (texture, animated) in animatedTextures)
                animated.UpdateChunkTexture(texture, gameTime);
        foreach (var section in batches.Values)
        foreach (var (texture, buffer, count, transparent) in section)
        {
            if (transparent) continue;
            effect.Parameters["BlockTexture"].SetValue(texture);
            effect.Parameters["Cutout"].SetValue(cutoutTextures.Contains(texture) ? 1f : 0f);
            chunk.GraphicsDevice.SetVertexBuffer(buffer);
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                chunk.GraphicsDevice.DrawPrimitives(PrimitiveType.TriangleList, 0, count / 3);
            }
        }
    }

    public void Draw(GameTime gameTime, bool transparent)
    {
        if (chunk.Game.Scene is not GameScene scene) return;
        var bounds = chunk.Octree.Bounds;
        bounds.Min -= new Vector3(0.5f);
        bounds.Max += new Vector3(0.5f);
        if (scene.ViewFrustum.Contains(bounds) == ContainmentType.Disjoint) return;
        if (batches.Count == 0) return;
        if (chunk.LocallyUpdating)
            foreach (var (texture, animated) in animatedTextures)
                animated.UpdateChunkTexture(texture, gameTime);
        var effect = scene.ChunkEffect;
        effect.World = Matrix.Identity;
        effect.View = scene.Camera.View;
        effect.Projection = scene.Camera.Projection;
        effect.DiffuseColor = Vector3.One;
        var cutout = scene.CutoutEffect;
        cutout.World = effect.World;
        cutout.View = effect.View;
        cutout.Projection = effect.Projection;
        cutout.DiffuseColor = effect.DiffuseColor;
        var device = chunk.GraphicsDevice;
        var oldBlend = device.BlendState;
        var oldDepth = device.DepthStencilState;
        var oldRasterizer = device.RasterizerState;
        device.RasterizerState = transparent ? RasterizerState.CullNone : oldRasterizer;
        try
        {
            foreach (var (sectionKey, section) in batches)
            foreach (var (texture, buffer, count, isTransparent) in section)
            {
                if (transparent != isTransparent) continue;
                scene.RecordChunkDraw(chunk);
                device.BlendState = transparent ? BlendState.AlphaBlend : BlendState.Opaque;
                device.DepthStencilState = transparent ? DepthStencilState.DepthRead : DepthStencilState.Default;
                Effect active;
                if (scene.SunShadows is { } shadows)
                {
                    active = shadows.ColorEffect();
                    active.Parameters["TerrainLighting"].SetValue(1f);
                    active.Parameters["TerrainTransparency"].SetValue(transparent ? 0.35f : 0f);
                    active.Parameters["BlockTexture"].SetValue(texture);
                    active.Parameters["Cutout"].SetValue(cutoutTextures.Contains(texture) ? 1f : 0f);
                    Rendering.NormalMaps.Bind(active, texture);
                    Rendering.SpecularMaps.Bind(active, texture);
                }
                else if (cutoutTextures.Contains(texture))
                {
                    cutout.Texture = texture;
                    active = cutout;
                }
                else
                {
                    effect.Alpha = transparent ? 0.65f : 1f;
                    effect.Texture = texture;
                    active = effect;
                }
                chunk.GraphicsDevice.SetVertexBuffer(buffer);
                foreach (var pass in active.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    chunk.GraphicsDevice.DrawPrimitives(PrimitiveType.TriangleList, 0, count / 3);
                }
            }
        }
        finally
        {
            effect.Alpha = 1f;
            device.BlendState = oldBlend;
            device.DepthStencilState = oldDepth;
            device.RasterizerState = oldRasterizer;
        }
    }

    public void Dispose()
    {
        foreach (var section in batches.Values)
            foreach (var (_, buffer, _, _) in section) buffer.Dispose();
    }
}