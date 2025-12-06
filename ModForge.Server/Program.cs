using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

TcpListener server = new TcpListener(IPAddress.Any, 7777);
List<TcpClient> clients = new();

server.Start();
Console.WriteLine("Server started on port 7777");

Thread acceptThread = new Thread(AcceptClients);
acceptThread.Start();

// Server console loop
while (true)
{
    string input = Console.ReadLine();
    if (input == "/quit")
    {
        break;
    }
    Broadcast("[SERVER] " + input);
}
    server.Stop();

void AcceptClients()
{
    while (true)
    {
        TcpClient client = server.AcceptTcpClient();
        clients.Add(client);
        Console.WriteLine("Client connected");
        Thread t = new Thread(() => HandleClient(client));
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
    catch { }
    Console.WriteLine("Client disconnected");
    clients.Remove(client);
    client.Close();
}

void Broadcast(string msg)
{
    byte[] data = Encoding.UTF8.GetBytes(msg);
    foreach (var c in clients.ToArray())
    {
        try
        {
            c.GetStream().Write(data, 0, data.Length);
        }
        catch
        {
            c.Close();
            clients.Remove(c);
        }
    }
}
