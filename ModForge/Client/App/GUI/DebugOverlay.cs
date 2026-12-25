using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.API.Scenes;
using ModForge.Core.Network;

namespace ModForge.Client.GUI;

public sealed class DebugOverlay(GameScene scene) : DrawableGameComponent(scene.Game)
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private KeyboardState previousKeyboard;
    private SpriteBatch batch;
    private SpriteFont font;
    private bool visible;
    private int frames;
    private int updates;
    private double fps;
    private double ups;
    private double download;
    private double upload;
    private double lastSample;
    private long lastReceived;
    private long lastSent;
    private long pendingPing;
    private double lastPingTime = double.NegativeInfinity;
    private double? pingMilliseconds;
    private (int usedKiB, int totalKiB)? videoMemory;
    private double lastVideoMemorySample = double.NegativeInfinity;
    private (int ready, int needed) chunkCounts;
    private double lastChunkCountSample = double.NegativeInfinity;

    protected override void LoadContent()
    {
        batch = new SpriteBatch(GraphicsDevice);
        font = Game.Content.Load<SpriteFont>("Orbitron");
        previousKeyboard = Keyboard.GetState();
    }

    public override void Update(GameTime gameTime)
    {
        HandleKeyboard(Keyboard.GetState(), Game.IsActive);
        updates++;
        double now = clock.Elapsed.TotalSeconds;
        UpdatePing(now);
        if (now - lastSample >= 1)
        {
            Sample(now - lastSample);
            lastSample = now;
        }
    }

    private void UpdatePing(double now)
    {
        if (!Client.IsConnected)
        {
            pendingPing = 0;
            pingMilliseconds = null;
            lastPingTime = double.NegativeInfinity;
            return;
        }
        if (pendingPing != 0 && now - lastPingTime >= 5)
        {
            pendingPing = 0;
            pingMilliseconds = null;
        }
        if (!visible || !scene.HasInitialState || pendingPing != 0 || now - lastPingTime < 2) return;
        long id = Stopwatch.GetTimestamp();
        var data = new byte[PingProtocol.PayloadSize];
        BinaryPrimitives.WriteInt64LittleEndian(data, id);
        lastPingTime = now;
        if (Client.TrySend(new NetworkPacket(PingProtocol.Code, data))) pendingPing = id;
        else Console.Error.WriteLine("Could not send ping request.");
    }

    internal bool Process(NetworkPacket packet)
    {
        if (packet.Code != PingProtocol.Code) return false;
        if (packet.Data.Length != PingProtocol.PayloadSize)
        {
            Console.Error.WriteLine("Invalid ping response.");
            return true;
        }
        long id = BinaryPrimitives.ReadInt64LittleEndian(packet.Data);
        if (pendingPing != 0 && id == pendingPing)
        {
            pingMilliseconds = Stopwatch.GetElapsedTime(pendingPing).TotalMilliseconds;
            pendingPing = 0;
        }
        return true;
    }

    internal void HandleKeyboard(KeyboardState keyboard, bool active)
    {
        if (active && !scene.IsPaused && scene.HasInitialState &&
            keyboard.IsKeyDown(Keys.F5) && previousKeyboard.IsKeyUp(Keys.F5))
        {
            visible = !visible;
            if (!visible)
            {
                pendingPing = 0;
                pingMilliseconds = null;
                lastPingTime = double.NegativeInfinity;
            }
        }
        previousKeyboard = keyboard;
    }

    private void Sample(double elapsed)
    {
        var (received, sent) = Client.TrafficBytes;
        fps = frames / elapsed;
        ups = updates / elapsed;
        download = Math.Max(0, received - lastReceived) / elapsed;
        upload = Math.Max(0, sent - lastSent) / elapsed;
        lastReceived = received;
        lastSent = sent;
        frames = updates = 0;
    }

    public override void Draw(GameTime gameTime)
    {
        frames++;
        if (!visible || !scene.HasInitialState) return;
        if (clock.Elapsed.TotalSeconds - lastVideoMemorySample >= 1)
        {
            videoMemory = GraphicsSelection.VideoMemory();
            lastVideoMemorySample = clock.Elapsed.TotalSeconds;
        }
        string text = DebugText();
        Vector2 size = font.MeasureString(text);
        var viewport = GraphicsDevice.Viewport;
        float scale = Math.Min(1f, Math.Min(Math.Max(1, viewport.Width - 16) / size.X,
            Math.Max(1, viewport.Height - 16) / size.Y));
        batch.Begin(depthStencilState: DepthStencilState.None);
        batch.Draw(Utils.BlankTexture(GraphicsDevice),
            new Rectangle(4, 4, (int)Math.Ceiling(size.X * scale) + 8, (int)Math.Ceiling(size.Y * scale) + 8),
            Color.Black * 0.7f);
        batch.DrawString(font, text, new Vector2(8, 8), Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        batch.End();
    }

    private string DebugText()
    {
        var position = scene.Player.Position;
        var rotation = scene.Camera.Rotation;
        var chunk = GameScene.ChunkPosition(position);
        // Counting walks every requested key, so it is not repeated each frame.
        if (clock.Elapsed.TotalSeconds - lastChunkCountSample >= 0.5)
        {
            chunkCounts = scene.DebugChunkCounts;
            lastChunkCountSample = clock.Elapsed.TotalSeconds;
        }
        var counts = chunkCounts;
        string ping = pingMilliseconds is double ms ? ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : "N/A";
        string vram = videoMemory is { } memory
            ? string.Format(CultureInfo.InvariantCulture, "{0:0}/{1:0} MiB (GPU-wide)", memory.usedKiB / 1024d, memory.totalKiB / 1024d)
            : "N/A";
        return string.Format(CultureInfo.InvariantCulture,
            "Position: {0:0.00}, {1:0.00}, {2:0.00}\nRotation: yaw {3:0.0}, pitch {4:0.0}\n" +
            "Chunk: {5}, {6}, {7}\nChunks ready/needed: {8}/{9}\nDrawing chunks: {15}\nUpdating chunks: {17}\nVRAM: {16}\n" +
            "FPS: {10:0}  UPS: {11:0}  Ping: {12}\nDownload: {13:0.0} KiB/s  Upload: {14:0.0} KiB/s",
            position.X, position.Y, position.Z, MathHelper.ToDegrees(rotation.Y), MathHelper.ToDegrees(rotation.X),
            chunk.x, chunk.y, chunk.z, counts.ready, counts.needed, fps, ups, ping, download / 1024, upload / 1024,
            scene.DebugDrawingChunks, vram, scene.DebugUpdatingChunks);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) batch?.Dispose();
        base.Dispose(disposing);
    }
}
