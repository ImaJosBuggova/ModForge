using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;

namespace ModForge.Client;

public class Client(string serverIP, IConvertible serverPort, string username)
{
    public event Action<string> OnServerMessage; 

    public readonly string ServerIP = serverIP;
    public readonly short ServerPort = Convert.ToInt16(serverPort);
    public readonly string Username = username ?? "";

    public bool Connected => client.Connected;

    //public readonly Dictionary<string, Action<Client, string>> ServerCommands = [];

    readonly TcpClient client = new ();
    NetworkStream stream;

    public void Connect()
    {
        client.Connect(ServerIP, ServerPort);
        stream = client.GetStream();
        new Thread(listnerThread) { IsBackground = true }.Start();

        // Send register message
        Send($"LOGIN {username}");
        //using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
        //writer.WriteLine($"register {username}");
    }

    public void Disconnect()
    {
        try { client?.Close(); } catch { }
    }

    public void Send(string message)
    {
        if (!Connected) return;

        byte[] payload = Encoding.UTF8.GetBytes(message);

        try
        {
            stream.Write(BitConverter.GetBytes(payload.Length), 0, 4);
            stream.Write(payload, 0, payload.Length);
        }
        catch
        {
            Disconnect();
        }
    }

    void listnerThread()
    {
        try
        {
            while (Connected)
            {
                byte[] lengthBytes = readExact(4);
                if (lengthBytes == null) break;
                int length = BitConverter.ToInt32(lengthBytes);

                Console.WriteLine(length);

                // Read payload
                byte[] data = readExact(length);
                if (data == null) break;

                string msg = Encoding.UTF8.GetString(data);

                Console.WriteLine(msg);

                OnServerMessage?.Invoke(msg);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("Listener error: " + ex.Message);
        }
    }

    byte[] readExact(int count)
    {
        byte[] buffer = new byte[count];
        int offset = 0;

        while (offset < count)
        {
            int read;
            try
            {
                read = stream.Read(buffer, offset, count - offset);
            }
            catch
            {
                return null;
            }

            if (read <= 0)
                return null;

            offset += read;
        }

        return buffer;
    }
}