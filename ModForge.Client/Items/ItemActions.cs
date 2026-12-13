using System;
using System.IO;
using System.Linq;
using System.Text;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client.Items;

public static class ItemActions
{
    public static bool SendChat(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Any(char.IsControl)) return false;
        message = message.Trim();
        if (message.StartsWith('/') || Encoding.UTF8.GetByteCount(message) > ChatProtocol.MaxMessageBytes)
            return false;
        return Client.TrySend(new(ChatProtocol.ClientMessage, Encoding.UTF8.GetBytes(message)));
    }
}