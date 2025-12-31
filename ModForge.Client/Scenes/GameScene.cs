using System;
using Microsoft.Xna.Framework;
using ModForge.Client.GUI;
using ModForge.Client.World;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client.Scenes;

public class GameScene(ModForge modForge) : Scene(modForge)
{
    public Player.Player Player { get; private set; }
    public PlayerHUD PlayerHUD { get; private set; }

    public InputManager InputManager { get; private set; } = new InputManager(modForge);

    public override void Initialize()
    {
        base.Initialize();

        Player = new Player.Player(this);
        Player.Position = new Vector3(0, 1, 0);
        PlayerHUD = new PlayerHUD(this);
        PlayerHUD.DrawOrder = 2;
        Game.Components.Add(InputManager);
        Add(Player);
        Game.Components.Add(PlayerHUD);

        Client.PacketReceived += (sender, packet) =>
        {
            if(packet.Code == 0) Console.WriteLine($"[Server] {System.Text.Encoding.UTF8.GetString(packet.Data)}");
            else if(packet.Code == 1) Add(new Chunk(this, packet.Data));
        };

        var chunkRange = 1;
        for(int x = -chunkRange; x <= chunkRange; x++)
        for(int y = -chunkRange; y <= chunkRange; y++)
        for(int z = -chunkRange; z <= chunkRange; z++)
            Client.Stream.SendPacket(new (1, new ChunkRequestData
            {
                X = (byte)(x + 128),
                Y = (byte)(y + 128),
                Z = (byte)(z + 128)
            }.Serialize()));

        Game.IsMouseVisible = false;
        Game.LockMouse = true;
    }
}