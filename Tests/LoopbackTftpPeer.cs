using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;

namespace Tests;

internal sealed class LoopbackTftpPeer : IDisposable
{
    private readonly UdpClient _socket = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly CancellationTokenSource _deadline = new(TimeSpan.FromSeconds(15));

    internal int Port => ((IPEndPoint)_socket.Client.LocalEndPoint!).Port;
    internal CancellationToken Deadline => _deadline.Token;
    internal bool HasPendingPackets => _socket.Available > 0;

    internal async Task<UdpReceiveResult> ReceiveAsync(ushort opcode)
    {
        var packet = await _socket.ReceiveAsync(Deadline);
        Assert.That(BinaryPrimitives.ReadUInt16BigEndian(packet.Buffer), Is.EqualTo(opcode));
        return packet;
    }

    internal async Task<UdpReceiveResult> ReceiveWriteRequestAsync(string target, int fileSize, int timeoutSeconds)
    {
        var packet = await ReceiveAsync(2);
        var fields = Encoding.ASCII.GetString(packet.Buffer.AsSpan(2)).Split('\0');
        Assert.That(fields[..2], Is.EqualTo(new[] { target, "netascii" }));
        Assert.That(fields[^1], Is.Empty);

        var options = fields[2..^1].Chunk(2).ToDictionary(pair => pair[0], pair => pair[1]);
        var expected = new Dictionary<string, string>
        {
            ["blksize"] = "512",
            ["timeout"] = Format(timeoutSeconds)
        };
        if (fileSize > 0)
            expected.Add("tsize", Format(fileSize));
        Assert.That(options, Is.EquivalentTo(expected));
        return packet;
    }

    internal async Task ReceiveDataAsync(IPEndPoint peer, ushort block, byte[] content)
    {
        var packet = await ReceiveAsync(3);
        Assert.That(packet.RemoteEndPoint, Is.EqualTo(peer));
        Assert.That(BinaryPrimitives.ReadUInt16BigEndian(packet.Buffer.AsSpan(2)), Is.EqualTo(block));
        Assert.That(packet.Buffer[4..], Is.EqualTo(content));
    }

    internal async Task ReceivePayloadAsync(IPEndPoint peer, byte[] payload, int blockSize = 512)
    {
        for (int offset = 0; offset <= payload.Length; offset += blockSize)
        {
            int length = Math.Min(blockSize, payload.Length - offset);
            ushort block = (ushort)(offset / blockSize + 1);
            await ReceiveDataAsync(peer, block, payload[offset..(offset + length)]);
            await AcknowledgeAsync(peer, block);
        }
    }

    internal ValueTask<int> AcknowledgeAsync(IPEndPoint peer, ushort block) =>
        SendAsync(peer, [0, 4, (byte)(block >> 8), (byte)block]);

    internal ValueTask<int> AcknowledgeOptionsAsync(IPEndPoint peer, int blockSize, int fileSize, int timeoutSeconds)
    {
        var options = string.Join('\0', "blksize", Format(blockSize), "timeout", Format(timeoutSeconds), "tsize", Format(fileSize));
        return SendAsync(peer, [0, 6, .. Encoding.ASCII.GetBytes(options), 0]);
    }

    internal ValueTask<int> RejectAsync(IPEndPoint peer, ushort code, string reason) =>
        SendAsync(peer, [0, 5, (byte)(code >> 8), (byte)code, .. Encoding.ASCII.GetBytes(reason), 0]);

    private ValueTask<int> SendAsync(IPEndPoint peer, byte[] packet) =>
        _socket.SendAsync(packet.AsMemory(), peer, Deadline);

    private static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

    public void Dispose()
    {
        _deadline.Dispose();
        _socket.Dispose();
    }
}
