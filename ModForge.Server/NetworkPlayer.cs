using System.Net.Sockets;
using ModForge.Server.Model;

namespace ModForge.Server;

public class NetworkPlayer(TcpClient client)
{
    public readonly TcpClient Client = client;
    public readonly NetworkStream Stream = client.GetStream();
    public Player? Player { get; set; }
    public bool LoggedIn => Player != null;
    public bool Connected => Client.Connected;
}