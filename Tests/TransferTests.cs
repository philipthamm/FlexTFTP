using System.Diagnostics;
using System.Globalization;
using FlexTFTP;
using FlexTFTP.Properties;
using NUnit.Framework;

namespace Tests;

[TestFixture]
[NonParallelizable]
public sealed class TransferTests
{
    private const string LoopbackHost = "127.0.0.1";
    private const string ExactBlock = "synthetic-exact-block.s19";
    private const string Preloader = "synthetic-preloader.s19";
    private const string Fpga = "synthetic-application.FPGA";

    private (int RetryCount, int Timeout, bool AutoForce, bool AutoPath, bool TypeDependentAutoPath, bool Colors) _previous;

    [SetUp]
    public void ConfigureTransferSettings()
    {
        var settings = Settings.Default;
        _previous = (settings.TransferRetryCount, settings.TransferTimeoutSec, settings.AutoForce,
            settings.AutoPath, settings.TypeDependendAutpPath, Utils.ConsoleColors);
        settings.TransferRetryCount = 1;
        settings.TransferTimeoutSec = 1;
        settings.AutoForce = false;
    }

    [TearDown]
    public void RestoreTransferSettings()
    {
        var settings = Settings.Default;
        settings.TransferRetryCount = _previous.RetryCount;
        settings.TransferTimeoutSec = _previous.Timeout;
        settings.AutoForce = _previous.AutoForce;
        settings.AutoPath = _previous.AutoPath;
        settings.TypeDependendAutpPath = _previous.TypeDependentAutoPath;
        Utils.ConsoleColors = _previous.Colors;
    }

    [TestCase(Preloader, "test/preloader", "test/preloader", 512, 1)]
    [TestCase(Preloader, "auto", "cpu/preloader", 512, 1)]
    [TestCase("synthetic-multi-target.s19", "auto", "cpu/distribution", 512, 2)]
    [TestCase(Fpga, "auto", "fpga/application", 128, 2)]
    [TestCase("synthetic-fallback.FPGA2", "auto", "fpga2/fallback", 256, 2)]
    public async Task CliUploadsSyntheticSRecords(
        string fixtureName, string path, string expectedTarget, int blockSize, int timeoutSeconds)
    {
        using var listener = new LoopbackTftpPeer();
        Settings.Default.TransferTimeoutSec = timeoutSeconds;
        string file = FirmwareTests.FixturePath(fixtureName);
        byte[] payload = File.ReadAllBytes(file);

        var upload = RunCliAsync(listener, file, path);
        var request = await listener.ReceiveWriteRequestAsync(expectedTarget, payload.Length, timeoutSeconds);
        if (blockSize == 512)
        {
            await listener.AcknowledgeAsync(request.RemoteEndPoint, 0);
            await listener.ReceivePayloadAsync(request.RemoteEndPoint, payload);
        }
        else
        {
            // A TFTP server can acknowledge the request from a separate transfer port.
            using var receiver = new LoopbackTftpPeer();
            await receiver.AcknowledgeOptionsAsync(request.RemoteEndPoint, blockSize, payload.Length, timeoutSeconds);
            await receiver.ReceivePayloadAsync(request.RemoteEndPoint, payload, blockSize);
        }

        Assert.That(await upload.WaitAsync(listener.Deadline), Is.Zero);
    }

    [Test]
    public async Task CliSendsTheAutoForcePathAndWaitsForTheFinalAcknowledgement()
    {
        using var server = new LoopbackTftpPeer();
        string file = FirmwareTests.FixturePath(ExactBlock);
        byte[] payload = File.ReadAllBytes(file);
        Assert.That(payload, Has.Length.EqualTo(512));

        var upload = RunCliAsync(server, file, "AuTo-FoRcE");
        var request = await server.ReceiveWriteRequestAsync("cpu/application -force", payload.Length, 1);
        await server.AcknowledgeAsync(request.RemoteEndPoint, 0);
        await server.ReceiveDataAsync(request.RemoteEndPoint, 1, payload);
        await server.AcknowledgeAsync(request.RemoteEndPoint, 1);

        await server.ReceiveDataAsync(request.RemoteEndPoint, 2, []);
        bool completedEarly = await Task.WhenAny(upload, Task.Delay(350, server.Deadline)) == upload;
        await server.AcknowledgeAsync(request.RemoteEndPoint, 2);

        Assert.That(await upload.WaitAsync(server.Deadline), Is.Zero);
        Assert.That(completedEarly, Is.False);
    }

    [Test]
    public async Task UploadsALargeSyntheticImageAcrossManyBlocks()
    {
        using var server = new LoopbackTftpPeer();
        using var transfer = new Transfer();
        byte[] image = File.ReadAllBytes(FirmwareTests.FixturePath("synthetic-multi-target.s19"));
        byte[] payload = new byte[image.Length * 512];
        for (int offset = 0; offset < payload.Length; offset += image.Length)
            image.CopyTo(payload, offset);

        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(file, payload);
            var target = new TransferRequest(file, "cpu/distribution", LoopbackHost, server.Port);

            Assert.That(transfer.StartTransfer(target), Is.True);
            var request = await server.ReceiveWriteRequestAsync(target.Path, payload.Length, 1);
            await server.AcknowledgeAsync(request.RemoteEndPoint, 0);
            await server.ReceivePayloadAsync(request.RemoteEndPoint, payload);

            await ProcessUntilCompleteAsync(transfer, server.Deadline);
            Assert.That(transfer.ActiveError, Is.False);
            Assert.That(transfer.TransferTotalKiloByte, Is.EqualTo(payload.Length / 1024));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestCase(59)]
    [TestCase(60)]
    [TestCase(99)]
    public async Task AdvertisesTheFullConfiguredRetryTimeout(int timeoutSeconds)
    {
        using var server = new LoopbackTftpPeer();
        using var transfer = new Transfer();
        Settings.Default.TransferTimeoutSec = timeoutSeconds;
        string file = FirmwareTests.FixturePath(Preloader);
        byte[] payload = File.ReadAllBytes(file);
        var target = new TransferRequest(file, "cpu/preloader", LoopbackHost, server.Port);

        Assert.That(transfer.StartTransfer(target), Is.True);
        var request = await server.ReceiveWriteRequestAsync(target.Path, payload.Length, timeoutSeconds);
        await server.AcknowledgeOptionsAsync(request.RemoteEndPoint, 512, payload.Length, timeoutSeconds);
        await server.ReceivePayloadAsync(request.RemoteEndPoint, payload);

        await ProcessUntilCompleteAsync(transfer, server.Deadline);
        Assert.That(transfer.ActiveError, Is.False);
    }

    [TestCase(0, 1)]
    [TestCase(1, 2)]
    [TestCase(2, 1)]
    public async Task ExhaustsTheConfiguredNumberOfRetriesAtTheConfiguredTimeout(int retryCount, int timeoutSeconds)
    {
        using var server = new LoopbackTftpPeer();
        using var transfer = new Transfer();
        Settings.Default.TransferRetryCount = retryCount;
        Settings.Default.TransferTimeoutSec = timeoutSeconds;
        string file = FirmwareTests.FixturePath(Preloader);
        var target = new TransferRequest(file, "cpu/preloader", LoopbackHost, server.Port);

        var elapsed = Stopwatch.StartNew();
        Assert.That(transfer.StartTransfer(target), Is.True);
        var first = await server.ReceiveWriteRequestAsync(target.Path, File.ReadAllBytes(file).Length, timeoutSeconds);
        for (int attempt = 0; attempt < retryCount; attempt++)
        {
            var retry = await server.ReceiveAsync(2);
            Assert.That(retry.RemoteEndPoint, Is.EqualTo(first.RemoteEndPoint));
            Assert.That(retry.Buffer, Is.EqualTo(first.Buffer));
        }

        await ProcessUntilCompleteAsync(transfer, server.Deadline);
        Assert.That(elapsed.Elapsed, Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds((retryCount + 1) * timeoutSeconds - 0.15)));
        Assert.That(server.HasPendingPackets, Is.False);
        Assert.That(transfer.ActiveError, Is.True);
        Assert.That(transfer.LastError, Is.EqualTo("Host unreachable!"));
    }

    [Test]
    public async Task RetransmitsDataWhenAnAcknowledgementIsLost()
    {
        using var server = new LoopbackTftpPeer();
        using var transfer = new Transfer();
        Settings.Default.TransferTimeoutSec = 2;
        string file = FirmwareTests.FixturePath(Preloader);
        byte[] payload = File.ReadAllBytes(file);
        var target = new TransferRequest(file, "cpu/preloader", LoopbackHost, server.Port);

        Assert.That(transfer.StartTransfer(target), Is.True);
        var request = await server.ReceiveWriteRequestAsync(target.Path, payload.Length, 2);
        var elapsed = Stopwatch.StartNew();
        await server.AcknowledgeOptionsAsync(request.RemoteEndPoint, 512, payload.Length, 2);
        await server.ReceiveDataAsync(request.RemoteEndPoint, 1, payload);
        await server.ReceiveDataAsync(request.RemoteEndPoint, 1, payload);
        Assert.That(elapsed.Elapsed, Is.InRange(TimeSpan.FromSeconds(1.75), TimeSpan.FromSeconds(4.75)));
        await server.AcknowledgeAsync(request.RemoteEndPoint, 1);

        await ProcessUntilCompleteAsync(transfer, server.Deadline);
        Assert.That(transfer.ActiveError, Is.False);
        Assert.That(transfer.LastFileSize, Is.EqualTo(payload.Length));
    }

    [TestCase(Preloader, "cpu/preloader", true, true)]
    [TestCase(Preloader, "ram/application", true, true)]
    [TestCase(Preloader, "cpu/preloader", false, false)]
    [TestCase(Preloader, "cpu/preloader -force", true, false)]
    [TestCase(Preloader, "fpga/application", true, false)]
    [TestCase(Fpga, "cpu/preloader", true, false)]
    public async Task RetriesDeviceTypeRejectionsOnlyForEligibleAutoForceTransfers(
        string fixtureName, string targetPath, bool autoForce, bool expectRetry)
    {
        using var server = new LoopbackTftpPeer();
        using var transfer = new Transfer();
        Settings.Default.AutoForce = autoForce;
        string file = FirmwareTests.FixturePath(fixtureName);
        byte[] payload = File.ReadAllBytes(file);
        var target = new TransferRequest(file, targetPath, LoopbackHost, server.Port);

        Assert.That(transfer.StartTransfer(target), Is.True);
        var first = await server.ReceiveWriteRequestAsync(targetPath, payload.Length, 1);
        await server.RejectAsync(first.RemoteEndPoint, 0, "Invalid device type");

        if (expectRetry)
        {
            await Task.WhenAll(AcceptForcedUploadAsync(), ProcessUntilCompleteAsync(transfer, server.Deadline));
            Assert.That(transfer.ActiveError, Is.False);
        }
        else
        {
            await ProcessUntilCompleteAsync(transfer, server.Deadline);
            Assert.That(server.HasPendingPackets, Is.False);
            Assert.That(transfer.ActiveError, Is.True);
            Assert.That(transfer.LastError, Is.EqualTo("Wrong target device or revision."));
        }

        async Task AcceptForcedUploadAsync()
        {
            var retry = await server.ReceiveWriteRequestAsync(targetPath + " -force", payload.Length, 1);
            await server.AcknowledgeAsync(retry.RemoteEndPoint, 0);
            await server.ReceivePayloadAsync(retry.RemoteEndPoint, payload);
        }
    }

    [Test]
    public async Task CliTestModeRestartsAnUploadAfterCrossingSixtyPercent()
    {
        using var server = new LoopbackTftpPeer();
        string file = FirmwareTests.FixturePath(Fpga);
        byte[] payload = File.ReadAllBytes(file);

        var upload = RunCliAsync(server, file, "auto", "test");
        var first = await server.ReceiveWriteRequestAsync("fpga/application", payload.Length, 1);
        await server.AcknowledgeAsync(first.RemoteEndPoint, 0);
        await server.ReceiveDataAsync(first.RemoteEndPoint, 1, payload[..512]);
        await server.AcknowledgeAsync(first.RemoteEndPoint, 1);
        await server.ReceiveDataAsync(first.RemoteEndPoint, 2, payload[512..]);
        await server.ReceiveAsync(5);

        var restart = await server.ReceiveWriteRequestAsync("fpga/application", payload.Length, 1);
        await server.RejectAsync(restart.RemoteEndPoint, 2, "Access violation");
        Assert.That(await upload.WaitAsync(server.Deadline), Is.EqualTo(1));
    }

    [Test]
    public async Task CancellingOneUploadAllowsAnEmptyFileToFinishOnTheNextUpload()
    {
        using var server = new LoopbackTftpPeer();
        string file = Path.GetTempFileName();
        try
        {
            using var transfer = new Transfer();
            var target = new TransferRequest(file, "cpu/application", LoopbackHost, server.Port);

            Assert.That(transfer.StartTransfer(target), Is.True);
            await server.ReceiveWriteRequestAsync(target.Path, 0, 1);
            Assert.That(transfer.StopTransfer(), Is.True);
            await server.ReceiveAsync(5);

            Assert.That(transfer.StartTransfer(target), Is.True);
            var request = await server.ReceiveWriteRequestAsync(target.Path, 0, 1);
            await server.AcknowledgeAsync(request.RemoteEndPoint, 0);
            await server.ReceivePayloadAsync(request.RemoteEndPoint, []);

            await ProcessUntilCompleteAsync(transfer, server.Deadline);
            Assert.That(transfer.ActiveError, Is.False);
            Assert.That(transfer.LastFileSize, Is.Zero);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static Task<int> RunCliAsync(LoopbackTftpPeer server, string file, string path, params string[] switches)
    {
        string port = server.Port.ToString(CultureInfo.InvariantCulture);
        return Task.Run(() => CommandLine.Run([file, path, LoopbackHost, port, .. switches]));
    }

    private static async Task ProcessUntilCompleteAsync(Transfer transfer, CancellationToken deadline)
    {
        while (transfer.InProgress())
        {
            transfer.ProcessCompletion();
            await Task.Delay(10, deadline);
        }
    }
}
