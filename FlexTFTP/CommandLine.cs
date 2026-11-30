using System.Net;
using System.Net.NetworkInformation;
using FlexTFTP.Properties;

namespace FlexTFTP;

internal static class CommandLine
{
    private const string DefaultHost = "192.168.1.15";
    private const int DefaultPort = 69;

    public static int Run(string[] args)
    {
        Utils.ConsoleColors = args.Contains("colors");
        bool waitForDevice = args.Contains("wait");
        bool testTransfers = args.Contains("test");

        string file = ReadArgument(args, 0);
        WriteHeader(file);

        if (!TryReadRequest(args, file, out var request))
            return 1;

        using var transfer = new Transfer();
        var elapsed = Upload(transfer, request, testTransfers);
        if (transfer.ActiveError)
        {
            Utils.WriteLine("(x) Error: " + transfer.LastError);
            Utils.WriteLine("(x) Transfer failed after " + Math.Round(elapsed.TotalSeconds) + "s!");
            return 1;
        }

        WriteCompletion("Transfer", transfer, elapsed);
        if (waitForDevice)
            WaitForDevice(request.Host);

        if (args.Contains("fpga") && file.EndsWith(".s19", StringComparison.OrdinalIgnoreCase))
            return UpdateFpga(request, waitForDevice);

        return 0;
    }

    private static void WriteHeader(string file)
    {
        string title = "FlexTFTP " + Utils.CurrentVersionString;
#if DEBUG
        title += " [DEBUG]";
#endif
        Utils.WriteLine("****************************************");
        Utils.WriteLine(title + " (started via CLI)");
        Utils.WriteLine("****************************************");
        Utils.WriteLine("(i) File: " + file);
    }

    private static bool TryReadRequest(string[] args, string file, out TransferRequest request)
    {
        request = default;
        Settings.Default.AutoForce = false;

        string path = ReadArgument(args, 1);
        string pathInfo = path;
        bool force = path.Equals("auto-force", StringComparison.OrdinalIgnoreCase);
        if (force || path.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            string? parsedPath = TargetPathParser.GetTargetPath(file);
            if (parsedPath == null)
            {
                Utils.WriteLine("(x) Unable to determine auto path (" + path + "). Exitcode 1");
                return false;
            }

            pathInfo = parsedPath + " (" + path + ")";
            path = force ? parsedPath + " -force" : parsedPath;
        }
        else
        {
            Settings.Default.AutoPath = false;
            Settings.Default.TypeDependendAutpPath = false;
        }

        string hostArgument = ReadArgument(args, 2);
        string host = UseDefault(hostArgument) ? DefaultHost : hostArgument;
        if (!IPAddress.TryParse(host, out _))
        {
            Utils.WriteLine("(x) Target IP is not a valid IPv4 (" + host + "). Exitcode 1");
            return false;
        }

        string portArgument = ReadArgument(args, 3);
        int port = UseDefault(portArgument) ? DefaultPort : int.Parse(portArgument);

        Utils.WriteLine("(i) Target: " + host + ":" + port + " " + pathInfo);
        request = new TransferRequest(file, path, host, port);
        return true;
    }

    private static string ReadArgument(string[] args, int index) =>
        index >= args.Length || args[index] is null or "colors" or "wait" or "test" ? "" : args[index];

    private static bool UseDefault(string value) =>
        value.Length == 0 || value.Equals("last", StringComparison.OrdinalIgnoreCase);

    private static TimeSpan Upload(Transfer transfer, TransferRequest request, bool testTransfers = false)
    {
        transfer.StartTransfer(request);
        Utils.WriteLine("Transfer started at " + DateTime.Now.ToString("HH:mm:ss") + "...");
        var startTime = DateTime.UtcNow;
        var lastProgressUpdate = startTime;
        int lastPercentage = 0;
        int iteration = 1;

        while (true)
        {
            transfer.ProcessCompletion();
            if (transfer.ActiveError)
                break;

            bool inProgress = transfer.InProgress();
            int percentage = inProgress ? Math.Min(transfer.Percentage, 99) : 100;

            if (inProgress && testTransfers && percentage >= 60)
            {
                transfer.StopTransfer();
                Thread.Sleep(100);
                transfer.StartTransfer(request);
                iteration++;
            }

            if (lastPercentage != percentage)
            {
                lastPercentage = percentage;
                lastProgressUpdate = DateTime.UtcNow;
                string iterationInfo = testTransfers ? $" ({iteration})" : "";
                string prefix = percentage < 100 ? "(!)" : "(+)";
                Utils.Write("\r                                                              \r");
                Utils.Write($"{prefix} Progress{iterationInfo}: {percentage}%");
            }
            else if (testTransfers && DateTime.UtcNow - lastProgressUpdate > TimeSpan.FromSeconds(2))
            {
                Console.WriteLine();
                Utils.WriteLine("(x) Detected hanging transmission");
                transfer.StopTransfer();
                break;
            }

            if (!inProgress)
                break;

            Thread.Sleep(100);
        }

        if (lastPercentage != 0)
            Console.WriteLine();

        return DateTime.UtcNow - startTime;
    }

    private static int UpdateFpga(TransferRequest request, bool waitForDevice)
    {
        Utils.WriteLine("(i) Starting FPGA compatibility check...");
        Transfer? transfer = null;
        try
        {
            var fpgaFile = FindFpgaUpdateAsync(request.Host, request.File).GetAwaiter().GetResult();
            if (string.IsNullOrEmpty(fpgaFile))
                return 0;

            Utils.WriteLine("(i) Starting automatic FPGA update...");
            transfer = new Transfer();
            var elapsed = Upload(transfer, request with { File = fpgaFile, Path = "fpga/application" });
            if (transfer.ActiveError)
            {
                Utils.WriteLine("(x) FPGA update failed: " + transfer.LastError);
                return 1;
            }

            WriteCompletion("FPGA update", transfer, elapsed);
            if (waitForDevice)
                WaitForDevice(request.Host);
        }
        catch (Exception exception)
        {
            Utils.WriteLine("(x) FPGA check failed: " + exception.Message);
        }

        finally
        {
            transfer?.Dispose();
        }

        return transfer?.ActiveError == true ? 1 : 0;
    }

    private static async Task<string?> FindFpgaUpdateAsync(string host, string file)
    {
        try
        {
            if (PingDevice.PingHost(host) != IPStatus.Success)
            {
                Utils.WriteLine("(i) Waiting for device to restart...");
                if (!PingDevice.Ping(host, (int)FpgaCompatibilityChecker.RestartTimeout.TotalSeconds, 3))
                {
                    Utils.WriteLine("(x) Device did not respond, skipping FPGA check");
                    return null;
                }
            }

            await Task.Delay(FpgaCompatibilityChecker.RestApiDelay);
            var missing = await FpgaCompatibilityChecker.FindMissingImagesAsync(host,
                reportReadError: message => Utils.WriteLine("(x) " + message));
            if (missing == null)
                return null;

            if (missing.Count == 0)
            {
                Utils.WriteLine("(+) FPGA compatibility check: OK");
                return null;
            }

            string details = string.Join(", ", missing.Select(slot => $"Type {slot.FpgaImage?.Type} (v{slot.FpgaImage?.Version})"));
            Utils.WriteLine("(!) FPGA Update required: " + details);
            return FindFpgaContainer(missing, file);
        }
        catch (Exception error)
        {
            Utils.WriteLine($"(x) FPGA check error: {error.Message}");
            return null;
        }
    }

    private static string? FindFpgaContainer(IReadOnlyList<FpgaSlot> missing, string file)
    {
        try
        {
            var (status, container) = FpgaFileFinder.FindInstalledContainer(missing, file,
                () => Utils.WriteLine("(i) Searching for matching FPGA container file..."));
            switch (status)
            {
                case FpgaContainerStatus.Found:
                    Utils.WriteLine($"(+) Found FPGA container: {Path.GetFileName(container)}");
                    return container;
                case FpgaContainerStatus.InstallationMissing:
                    Utils.WriteLine("(x) FL3X Config not found, cannot auto-update FPGA images");
                    break;
                case FpgaContainerStatus.VariantsMissing:
                    Utils.WriteLine("(x) FL3X Config Variants folder not found");
                    break;
                case FpgaContainerStatus.ContainerMissing:
                    Utils.WriteLine($"(x) No matching FPGA container file found for types: {string.Join(", ", missing.Select(slot => slot.FpgaImage?.Type))}");
                    break;
            }
        }
        catch (Exception error)
        {
            Utils.WriteLine($"(x) Failed to find FPGA container: {error.Message}");
        }

        return null;
    }

    private static void WaitForDevice(string host)
    {
        Thread.Sleep(500);
        try
        {
            PingDevice.Ping(host, 60, 3);
        }
        catch (Exception)
        {
            Utils.WriteLine("(x) Exception occurred while waiting for device");
        }
    }

    private static void WriteCompletion(string operation, Transfer transfer, TimeSpan elapsed)
    {
        double speed = Math.Round(transfer.LastFileSize / 1024D / 1024D / elapsed.TotalSeconds, 2);
        Utils.WriteLine($"(+) {operation} finished in {Math.Round(elapsed.TotalSeconds)}s ({speed}MB/s)");
    }
}
