using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using FlexTFTP;
using FlexTFTP.Properties;
using NUnit.Framework;

namespace Tests;

[TestFixture]
public sealed class TransferTests
{
    [Test]
    public async Task CliSendsTheAutoForcePathAndWaitsForTheFinalAcknowledgement()
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var directory = Directory.CreateTempSubdirectory("flextftp-upload-");
        bool autoForce = Settings.Default.AutoForce;

        try
        {
            string file = Path.Combine(directory.FullName, "firmware.s19");
            string port = ((IPEndPoint)server.Client.LocalEndPoint!).Port.ToString(CultureInfo.InvariantCulture);
            byte[] payload = Encoding.ASCII.GetBytes((FirmwareTests.Header("3-01050A01_application.s19") + "\n").PadRight(512, ' '));
            File.WriteAllBytes(file, payload);

            var upload = Task.Run(() => CommandLine.Run([file, "AuTo-FoRcE", "127.0.0.1", port]));
            var request = await ReceiveAsync(server, 2, timeout.Token);
            Assert.That(Encoding.ASCII.GetString(request.Buffer, 2, request.Buffer.Length - 2).Split('\0')[0],
                Is.EqualTo("cpu/application -force"));

            await AcknowledgeAsync(server, request.RemoteEndPoint, 0);
            var first = await ReceiveAsync(server, 3, timeout.Token);
            Assert.That(first.Buffer[..4], Is.EqualTo(new byte[] { 0, 3, 0, 1 }));
            Assert.That(first.Buffer[4..], Is.EqualTo(payload));
            await AcknowledgeAsync(server, first.RemoteEndPoint, 1);

            var last = await ReceiveAsync(server, 3, timeout.Token);
            Assert.That(last.Buffer, Is.EqualTo(new byte[] { 0, 3, 0, 2 }));
            var completedEarly = await Task.WhenAny(upload, Task.Delay(350, timeout.Token)) == upload;
            await AcknowledgeAsync(server, last.RemoteEndPoint, 2);

            Assert.That(await upload.WaitAsync(timeout.Token), Is.Zero);
            Assert.That(completedEarly, Is.False);
        }
        finally
        {
            Settings.Default.AutoForce = autoForce;
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task CancellingOneUploadAllowsAnEmptyFileToFinishOnTheNextUpload()
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        string file = Path.GetTempFileName();

        try
        {
            using var transfer = new Transfer();
            var target = new TransferRequest(file, "cpu/application", "127.0.0.1", ((IPEndPoint)server.Client.LocalEndPoint!).Port);

            Assert.That(transfer.StartTransfer(target), Is.True);
            await ReceiveAsync(server, 2, timeout.Token);
            Assert.That(transfer.StopTransfer(), Is.True);
            await ReceiveAsync(server, 5, timeout.Token);

            Assert.That(transfer.StartTransfer(target), Is.True);
            var next = await ReceiveAsync(server, 2, timeout.Token);
            await AcknowledgeAsync(server, next.RemoteEndPoint, 0);
            var data = await ReceiveAsync(server, 3, timeout.Token);
            Assert.That(data.Buffer, Is.EqualTo(new byte[] { 0, 3, 0, 1 }));
            await AcknowledgeAsync(server, data.RemoteEndPoint, 1);

            while (transfer.InProgress())
            {
                transfer.ProcessCompletion();
                await Task.Delay(10, timeout.Token);
            }

            Assert.That(transfer.ActiveError, Is.False);
            Assert.That(transfer.LastFileSize, Is.Zero);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static async Task<UdpReceiveResult> ReceiveAsync(UdpClient server, byte opcode, CancellationToken cancellation)
    {
        var packet = await server.ReceiveAsync(cancellation);
        Assert.That(packet.Buffer[..2], Is.EqualTo(new byte[] { 0, opcode }));
        return packet;
    }

    private static Task<int> AcknowledgeAsync(UdpClient server, IPEndPoint peer, byte block) =>
        server.SendAsync(new byte[] { 0, 4, 0, block }, 4, peer);
}
