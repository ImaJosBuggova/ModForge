using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

TcpListener server = new(IPAddress.Any, 7777);
List<TcpClient> clients = new List<TcpClient>();
object clientsLock = new();

server.Start();
Console.WriteLine("Server started on port 7777");

Thread acceptThread = new(AcceptClients);
acceptThread.Start();

// Server console loop
while (true)
{
    string input = Console.ReadLine();
    if (input == "/quit") break;
    Broadcast("[SERVER] " + input);
}

server.Stop();
acceptThread.Join();

lock (clientsLock)
{
    foreach (var c in clients) c.Close();
    clients.Clear();
}

void AcceptClients()
{
    while (true)
    {
        TcpClient client;
        try
        {
            client = server.AcceptTcpClient();
        }
        catch (SocketException)
        {
            // listener stopped -> exit accept loop
            break;
        }

        lock (clientsLock) clients.Add(client);
        Console.WriteLine("Client connected");
        Thread t = new(() => HandleClient(client));
        t.IsBackground = true;
        t.Start();
    }
}

void HandleClient(TcpClient client)
{
    NetworkStream stream = client.GetStream();
    byte[] buffer = new byte[1024];
    try
    {
        while (true)
        {
            int bytes = stream.Read(buffer, 0, buffer.Length);
            if (bytes == 0)
                break;
            string message = Encoding.UTF8.GetString(buffer, 0, bytes);
            Console.WriteLine("Client: " + message);
            Broadcast(message);
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Client error: {ex.Message}");
    }
    finally
    {
        Console.WriteLine("Client disconnected");
        lock (clientsLock) clients.Remove(client);
        try { client.Close(); } catch { }
    }
}

void Broadcast(string msg)
{
    byte[] data = Encoding.UTF8.GetBytes(msg);

    foreach (var c in clients)
    {
        try
        {
            c.GetStream().Write(data, 0, data.Length);
        }
        catch
        {
            try { c.Close(); } catch { }
        }
    }
}