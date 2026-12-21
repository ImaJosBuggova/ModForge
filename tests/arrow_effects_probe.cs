using System.Collections;
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Rendering;
using ModForge.Client.Items;
using ModForge.Client.Scenes;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;

using var game = new ModForge.Client.ModForge();
game.Scene = new ProbeScene(game);
game.Run();

sealed class ProbeScene(ModForge.Client.ModForge game) : Scene(game)
{
    private bool tested;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public override void Draw(GameTime gameTime)
    {
        if (tested) return;
        tested = true;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var shooterClient = new TcpClient();
        shooterClient.Connect((IPEndPoint)listener.LocalEndpoint);
        using var shooterSocket = listener.AcceptTcpClient();
        using var observerClient = new TcpClient();
        observerClient.Connect((IPEndPoint)listener.LocalEndpoint);
        using var observerSocket = listener.AcceptTcpClient();
        var shooter = new NetworkPlayer(shooterSocket) { Player = new ModForge.Server.Model.Player { Username = "shooter" },
            Transform = new PlayerTransformData(), HasTransform = true };
        var observer = new NetworkPlayer(observerSocket) { Player = new ModForge.Server.Model.Player { Username = "observer" } };
        observer.VisiblePlayers.Add(shooter.Id);
        Server.Players.TryAdd(shooter, 0);
        Server.Players.TryAdd(observer, 0);
        typeof(PlayerReplication).GetMethod("BroadcastArrow", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [shooter, 0]);
        shooterClient.GetStream().ReadTimeout = 1000;
        observerClient.GetStream().ReadTimeout = 1000;
        var echo = shooterClient.GetStream().HandlePacket()!;
        var observed = observerClient.GetStream().HandlePacket()!;
        Check(echo != null && observed != null && echo.Code == CombatProtocol.ArrowEvent &&
            echo.Data.SequenceEqual(observed.Data), "Shooter and observer must receive the same server event");
        Check(!shooterClient.GetStream().DataAvailable && !observerClient.GetStream().DataAvailable,
            "Server sent duplicate arrow events");
        Server.Players.TryRemove(shooter, out _);
        Server.Players.TryRemove(observer, out _);

        var scene = new GameScene(Game);
        ModForge.Client.ModLoader.Mods.Add(typeof(ProbeArrow).Assembly);
        using var itemRenderer = new ItemRenderer(scene);
        typeof(GameScene).GetProperty("ItemRenderer")!.SetValue(scene, itemRenderer);
        scene.Camera.AspectRatio = 4f / 3f;
        scene.Camera.Position = new Vector3(0, 1.8f, 0);
        using var effects = new ArrowEffects(scene);
        effects.Initialize();
        using var target = new RenderTarget2D(GraphicsDevice, 320, 240, false, SurfaceFormat.Color, DepthFormat.Depth24);
        var oldTargets = GraphicsDevice.GetRenderTargets();
        int Pixels()
        {
            GraphicsDevice.SetRenderTarget(target);
            GraphicsDevice.Clear(Color.Black);
            effects.Draw(gameTime);
            var pixels = new Color[320 * 240];
            target.GetData(pixels);
            return pixels.Count(pixel => pixel.R != 0 || pixel.G != 0 || pixel.B != 0);
        }
        var arrows = (IList)typeof(ArrowEffects).GetField("arrows", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(effects)!;
        void Advance(double seconds) => effects.Update(new GameTime(TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(seconds)));
        Check(Pixels() == 0 && arrows.Count == 0, "Unexpected arrow before firing");
        effects.Predict(100, scene.Camera.Position, Vector3.Forward, 0);
        Check(arrows.Count == 1 && Pixels() > 0, "Predicted arrow must render without a server response");
        var accepted = new byte[37];
        BinaryPrimitives.WriteInt32LittleEndian(accepted, 100);
        accepted[4] = 1;
        echo.Data.CopyTo(accepted, 5);
        effects.Process(new NetworkPacket(CombatProtocol.ShotResultCode, accepted));
        Check(arrows.Count == 1, "Confirmation duplicated the predicted arrow");
        Advance(1);
        effects.Predict(101, scene.Camera.Position, Vector3.Forward, 0);
        var rejected = new byte[5];
        BinaryPrimitives.WriteInt32LittleEndian(rejected, 101);
        effects.Process(new NetworkPacket(CombatProtocol.ShotResultCode, rejected));
        Check(arrows.Count == 0, "Rejected predicted arrow was not removed");
        effects.Predict(102, scene.Camera.Position, Vector3.Forward, 0);
        Advance(6);
        Check(arrows.Count == 0, "Timed-out predicted arrow remained visible");
        Check(effects.Process(echo) && arrows.Count == 1, "A server echo must create exactly one effect");
        Advance(0.05);
        Check(Pixels() >= 2, "The shooter's arrow is not visible beyond the near plane");
        Check(ProbeArrow.ModelReads > 0, "Flying arrow did not use the registered item model");
        Advance(0.15);
        Check(Pixels() > 0, "The shooter's arrow disappeared at a slower frame rate");
        Advance(0.2);
        Check(Pixels() > 0, "The shooter's arrow disappeared before reaching its range");
        Advance(0.19);
        Check(Pixels() > 0, "The shooter's arrow disappeared near maximum range");
        scene.Camera.Rotation = new Quaternion(0, MathHelper.Pi, 0, 0);
        Check(Pixels() == 0, "An arrow behind the camera must be clipped");
        scene.Camera.Position = new Vector3(3, 1.8f, 3);
        scene.Camera.Rotation = new Quaternion(0, MathHelper.PiOver4, 0, 0);
        Advance(1);
        effects.Process(observed);
        Advance(0.05);
        Check(Pixels() >= 2, "A third-person shot must remain visible in the world");
        Advance(1);
        Check(arrows.Count == 0, "Arrow did not expire");
        Check(effects.Process(observed) && arrows.Count == 1, "Observer event did not create an effect");
        Advance(0.05);
        Check(Pixels() >= 2, "Observer did not see the server shot");
        Check(effects.Process(observed) && arrows.Count == 2, "Distinct server events must not be suppressed");
        Advance(1);

        var vertical = new ArrowShotData { ShooterId = shooter.Id, OriginY = 1.8f, DirectionY = 1 };
        scene.Camera.Position = new Vector3(0, 1.8f, 0);
        scene.Camera.Rotation = new Quaternion(MathHelper.PiOver2 - 0.01f, 0, 0, 0);
        effects.Process(new NetworkPacket(CombatProtocol.ArrowEvent, vertical.Serialize()));
        Advance(0.05);
        Check(Pixels() >= 2, "Near-vertical shooter arrow is not visible");
        Advance(1);

        var remote = new ModForge.Client.Entities.RemotePlayer(scene, new PlayerStateData {
            Id = 42, Username = "target", Transform = new PlayerTransformData { PositionZ = -5 } });
        remote.Apply(new PlayerStateData { Id = 42, Username = "target", Transform = new PlayerTransformData { PositionZ = -5 } }, true);
        var players = (IDictionary)typeof(GameScene).GetField("players", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scene)!;
        players.Add(42, remote);
        var shot = echo.AsType<ArrowShotData>();
        shot.TargetId = 42;
        effects.Process(new NetworkPacket(CombatProtocol.ArrowEvent, shot.Serialize()));
        float distance = (float)arrows[0]!.GetType().GetField("Distance")!.GetValue(arrows[0])!;
        Check(Math.Abs(distance - 4.7f) < 0.01f, "Remote target must limit the authoritative ray");
        Advance(1);

        var local = new ModForge.Client.Entities.Player(scene) { Position = new Vector3(0, 0, -5) };
        typeof(GameScene).GetProperty("Player")!.SetValue(scene, local);
        scene.Camera.Position = new Vector3(0, 1.8f, -5);
        shot.TargetId = 999;
        effects.Process(new NetworkPacket(CombatProtocol.ArrowEvent, shot.Serialize()));
        distance = (float)arrows[0]!.GetType().GetField("Distance")!.GetValue(arrows[0])!;
        Check(Math.Abs(distance - 4.7f) < 0.01f, "Local target must limit the authoritative ray");
        Advance(1);
        Check(effects.Process(new NetworkPacket(CombatProtocol.ArrowEvent, [1])) && arrows.Count == 0,
            "Malformed arrow events must not create effects");
        shot.DirectionZ = 0;
        Check(effects.Process(new NetworkPacket(CombatProtocol.ArrowEvent, shot.Serialize())) && arrows.Count == 0,
            "Invalid arrow directions must not create effects");
        GraphicsDevice.SetRenderTargets(oldTargets);
        Console.WriteLine("arrow effects passed");
        Game.Exit();
    }

    public sealed class ProbeArrow : Item
    {
        public static int ModelReads;
        public override string Id => CombatProtocol.Arrow;
        public override string Name => "Probe arrow";
        public override string Icon => "A";
        public override Color Color => Color.White;
        public override IReadOnlyList<ItemPart> Model
        {
            get
            {
                ModelReads++;
                return [new(new Vector3(0.06f, 0.9f, 0.06f), new Vector3(0, 0.45f, 0), Color.White)];
            }
        }
        public override void Use(GameScene scene) { }
    }
}