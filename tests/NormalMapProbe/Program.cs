using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BaseMod.Client;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client;
using ModForge.Client.Blocks;
using ModForge.Client.Rendering;
using ModForge.Client.Scenes;

using var game = new ModForge.Client.ModForge();
var probe = new NormalMapProbe(game);
game.Scene = probe;
game.Run();
if (!probe.Passed) throw new Exception("Normal map probe did not run");
Console.WriteLine("Normal map probe passed");

sealed class NormalMapProbe(ModForge.Client.ModForge game) : Scene(game)
{
    public bool Passed { get; private set; }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public override void Draw(GameTime gameTime)
    {
        if (Passed) return;
        CheckBlockTextures();
        CheckLoading();
        CheckShader();
        Passed = true;
        Game.Exit();
    }

    // Loads textures through the real Base blocks, the same way ChunkMesh obtains them.
    private void CheckBlockTextures()
    {
        IChunkBatchedBlock[] blocks = [new AndesiteBlock(this), new BricksBlock(this), new CobblestoneBlock(this),
            new DirtBlock(this), new GraniteBlock(this), new GrassBlock(this), new GravelBlock(this),
            new IronBlock(this), new LeavesBlock(this), new LogBlock(this), new PlanksBlock(this), new SandBlock(this),
            new SandstoneBlock(this), new SnowBlock(this), new StoneBlock(this)];
        foreach (var (quality, size) in new[] { (TextureQualityLevel.High, 256),
                     (TextureQualityLevel.Medium, 128), (TextureQualityLevel.Low, 64) })
        {
            GameSettings.Current.TextureQuality = quality;
            var contents = new HashSet<string>();
            foreach (var block in blocks)
            for (int face = 0; face < 6; face++)
            {
                var normal = NormalMaps.Get(block.GetChunkTexture(face));
                Check(normal != null && normal.Width == size && normal.Height == size,
                    $"{block.GetType().Name} face {face} needs a {size}px normal map at {quality}");
                var specular = SpecularMaps.Get(block.GetChunkTexture(face));
                Check(specular != null && specular.Width == size && specular.Height == size,
                    $"{block.GetType().Name} face {face} needs a {size}px specular map at {quality}");
                var pixels = new Color[size * size];
                normal!.GetData(pixels);
                contents.Add(Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(pixels.AsSpan()))));
            }
            Check(contents.Count == 17, $"Expected 17 distinct terrain normal maps, got {contents.Count}");
        }
        GameSettings.Current.TextureQuality = TextureQualityLevel.High;
    }

    private void CheckLoading()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "normal-fixtures");
        Directory.CreateDirectory(directory);
        void Write(string name, int size, params Color[] pixels)
        {
            using var texture = new Texture2D(GraphicsDevice, size, size);
            texture.SetData(pixels);
            using var stream = File.Create(Path.Combine(directory, name));
            texture.SaveAsPng(stream, size, size);
        }
        try
        {
            Color right = new(218, 128, 218), left = new(38, 128, 218);
            Write("bumpy_n.png", 2, right, left, right, left);
            using var albedo = new Texture2D(GraphicsDevice, 1, 1);
            using var plain = new Texture2D(GraphicsDevice, 1, 1);
            Check(NormalMaps.Load(plain, Path.Combine(directory, "plain.png")) == null &&
                NormalMaps.Get(plain) == null, "A texture without a normal map must stay flat");
            using var normal = NormalMaps.Load(albedo, Path.Combine(directory, "bumpy.png"));
            Check(NormalMaps.Get(albedo) == normal && normal.Width == 1, "Normal map must follow texture size");
            var pixel = new Color[1];
            normal.GetData(pixel);
            Check(Math.Abs(pixel[0].R - 128) <= 1 && pixel[0].B >= 254,
                "Downscaling must average and renormalize directions");
            Write("material_s.png", 2, new Color(40, 0, 100), new Color(80, 255, 140),
                new Color(40, 0, 100), new Color(80, 255, 140));
            Check(SpecularMaps.Load(plain, Path.Combine(directory, "plain.png")) == null,
                "A texture without a specular map must use the default material");
            using var specular = SpecularMaps.Load(albedo, Path.Combine(directory, "material.png"));
            Check(SpecularMaps.Get(albedo) == specular && specular.Width == 1,
                "Specular map must follow texture size");
            specular.GetData(pixel);
            Check(Math.Abs(pixel[0].R - 60) <= 1 && Math.Abs(pixel[0].G - 128) <= 1 &&
                Math.Abs(pixel[0].B - 120) <= 1, "Specular downscaling must average material channels");
        }
        finally { Directory.Delete(directory, true); }
    }

    // Renders one texel of each cube face through the real terrain effect.
    private void CheckShader()
    {
        using var stream = typeof(NormalMaps).Assembly.GetManifestResourceStream("ModForge.Client.SunShadows.mgfxo")!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        using var effect = new Effect(GraphicsDevice, bytes.ToArray());
        using var target = new RenderTarget2D(GraphicsDevice, 16, 16);
        Texture2D Solid(Color color)
        {
            var texture = new Texture2D(GraphicsDevice, 1, 1);
            texture.SetData(new[] { color });
            return texture;
        }
        using var unshadowed = Solid(Color.White);
        using var flat = Solid(new Color(100, 100, 100));
        var tilted = new (string name, Vector2 tilt, Texture2D albedo)[]
        {
            ("right", new(0.6f, 0), Solid(new Color(100, 100, 100))),
            ("left", new(-0.6f, 0), Solid(new Color(100, 100, 100))),
            ("up", new(0, 0.6f), Solid(new Color(100, 100, 100))),
            ("down", new(0, -0.6f), Solid(new Color(100, 100, 100)))
        };
        foreach (var (_, tilt, albedo) in tilted)
            NormalMaps.Register(albedo, Solid(new Color(new Vector3(tilt, 0.8f) * 0.5f + new Vector3(0.5f))));

        // Outward normal plus the world directions of the image's right and top edges, as ChunkMesh maps them.
        (Vector3 normal, Vector3 right, Vector3 up)[] faces =
        [
            (Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY), (-Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY),
            (-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY), (Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY),
            (Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ), (-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ)
        ];
        GraphicsDevice.RasterizerState = RasterizerState.CullNone;
        foreach (var (normal, right, up) in faces)
        {
            VertexPositionColorTexture Corner(float x, float y) => new(
                normal * 0.5f + right * x + up * y, Color.White, new Vector2(x + 0.5f, 0.5f - y));
            var quad = new[] { Corner(-.5f, -.5f), Corner(.5f, -.5f), Corner(.5f, .5f),
                Corner(-.5f, -.5f), Corner(.5f, .5f), Corner(-.5f, .5f) };
            int Render(Texture2D albedo, Vector3 sun, Vector3? camera = null, Texture2D? shadowMap = null)
            {
                Vector3 lightUp = Math.Abs(sun.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY;
                effect.CurrentTechnique = effect.Techniques["ShadowColor"];
                effect.Parameters["ViewProjection"].SetValue(
                    Matrix.CreateLookAt(normal * 5, Vector3.Zero, up) * Matrix.CreateOrthographic(1, 1, 1, 10));
                effect.Parameters["CameraPosition"].SetValue(camera ?? normal * 5);
                effect.Parameters["LightViewProjection"].SetValue(
                    Matrix.CreateLookAt(sun * 100, Vector3.Zero, lightUp) * Matrix.CreateOrthographic(8, 8, 1, 200));
                effect.Parameters["WorldLight"].SetValue(1f);
                effect.Parameters["ShadowStrength"].SetValue(0.55f);
                effect.Parameters["SunStrength"].SetValue(1f);
                effect.Parameters["ShadowTexelSize"].SetValue(1f / 1024);
                effect.Parameters["Cutout"].SetValue(0f);
                effect.Parameters["ShadowMap"].SetValue(shadowMap ?? unshadowed);
                effect.Parameters["BlockTexture"].SetValue(albedo);
                NormalMaps.Bind(effect, albedo);
                SpecularMaps.Bind(effect, albedo);
                GraphicsDevice.SetRenderTarget(target);
                GraphicsDevice.Clear(Color.Black);
                effect.CurrentTechnique.Passes[0].Apply();
                GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleList, quad, 0, 2);
                GraphicsDevice.SetRenderTarget(null);
                var pixels = new Color[16 * 16];
                target.GetData(pixels);
                return pixels[8 * 16 + 8].R;
            }
            Vector3 Toward(Vector3 side) => Vector3.Normalize(normal + side);
            foreach (var (name, tilt, albedo) in tilted)
            {
                Vector3 side = right * MathF.Sign(tilt.X) + up * MathF.Sign(tilt.Y);
                int lit = Render(albedo, Toward(side)), unlit = Render(albedo, Toward(-side));
                int baseline = Render(flat, Toward(side));
                Check(lit > baseline + 3 && unlit < baseline - 3,
                    $"Face {normal}, {name} tilt: flat={baseline}, toward={lit}, away={unlit}");
            }
            if (normal == Vector3.UnitZ)
            {
                using var metal = Solid(new Color(100, 100, 100));
                using var material = Solid(new Color(80, 255, 128));
                SpecularMaps.Register(metal, material);
                Vector3 sun = Vector3.Normalize(normal + right * 0.5f);
                int highlight = Render(metal, sun, normal * 5 - right * 2.5f);
                int away = Render(metal, sun, normal * 5 + right * 4f);
                Check(highlight > away + 10,
                    $"Metal highlight must depend on viewing direction: highlight={highlight}, away={away}");
                using var shadowed = Solid(Color.Black);
                int shadow = Render(metal, sun, normal * 5 - right * 2.5f, shadowed);
                Check(shadow < highlight - 10,
                    $"Shadows must suppress direct specular light: lit={highlight}, shadowed={shadow}");
                var iron = new IronBlock(this).GetChunkTexture();
                int ironHighlight = Render(iron, sun, normal * 5 - right * 2.5f);
                int ironAway = Render(iron, sun, normal * 5 + right * 4f);
                Check(ironHighlight > ironAway + 5,
                    $"Base iron texture must show a visible highlight: highlight={ironHighlight}, away={ironAway}");
            }
        }
    }
}
