using System.Net.Sockets;

namespace ModForge.Core.Network;

/// <summary>
/// A <see cref="NetworkStream"/> that counts the bytes actually read from and written to its
/// socket. Server connections use this instance so the upload/download totals of every client
/// (and of the whole server) can be reported.
/// </summary>
public sealed class CountingNetworkStream : NetworkStream
{
    private long bytesRead;
    private long bytesWritten;

    public CountingNetworkStream(Socket socket) : base(socket)
    {
    }

    /// <summary>Bytes received from the peer (client upload when used by the server).</summary>
    public long BytesRead => Interlocked.Read(ref bytesRead);

    /// <summary>Bytes sent to the peer (client download when used by the server).</summary>
    public long BytesWritten => Interlocked.Read(ref bytesWritten);

    public override int Read(byte[] buffer, int offset, int count)
    {
        int read = base.Read(buffer, offset, count);
        if (read > 0) Interlocked.Add(ref bytesRead, read);
        return read;
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        base.Write(buffer);
        if (buffer.Length > 0) Interlocked.Add(ref bytesWritten, buffer.Length);
    }
}