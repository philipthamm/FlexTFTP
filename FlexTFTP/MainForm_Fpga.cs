using System.Diagnostics;
using System.Net.NetworkInformation;
using FlexTFTP.Properties;

namespace FlexTFTP;

public partial class FlexTftpForm
{
    private CancellationTokenSource? _fpgaCheck;

    private bool IsFpgaCheckInProgress => _fpgaCheck != null;

    internal bool CancelFpgaCheck()
    {
        if (_fpgaCheck == null)
            return false;

        _fpgaCheck.Cancel();
        return true;
    }

    internal async void StartFpgaCheck(string host, string? firmwareFile)
    {
        CancelFpgaCheck();
        using var check = new CancellationTokenSource();
        _fpgaCheck = check;
        SetTransferStateButtonText("Cancel FPGA");

        try
        {
            if (string.IsNullOrEmpty(host) || !await WaitForFpgaDeviceAsync(host, check.Token))
                return;

            await Task.Delay(FpgaCompatibilityChecker.RestApiDelay, check.Token);
            var missing = await FpgaCompatibilityChecker.FindMissingImagesAsync(host,
                () => OutputBox.AddLine("Failed to check for required FPGA images", Color.Gray, true),
                cancellation: check.Token);

            check.Token.ThrowIfCancellationRequested();
            if (missing == null)
                return;

            if (missing.Count == 0)
            {
                OutputBox.AddLine("FPGA compatibility check: OK", Color.Green, true);
                return;
            }

            string details = string.Join(", ", missing.Select(slot => $"{slot.FpgaImage?.Type} v{slot.FpgaImage?.Version}"));
            OutputBox.AddLine($"FPGA Update required: {details}", Color.DarkRed, true);
            if (Settings.Default.AutoFpgaUpdate)
                await StartFpgaUpdateAsync(host, firmwareFile, missing, check);
        }
        catch (OperationCanceledException) when (check.IsCancellationRequested)
        {
            if (_fpgaCheck == check && !IsDisposed && !Disposing)
                OutputBox.AddLine("FPGA check cancelled!", Color.Orange, true);
        }
        catch (Exception error)
        {
            Trace.TraceWarning("Check FPGA compatibility: {0}", error.Message);
        }
        finally
        {
            if (_fpgaCheck == check)
            {
                _fpgaCheck = null;
                if (!IsDisposed && !Disposing && !Transfer.InProgress())
                    SetTransferStateButtonText("Download");
            }
        }
    }

    private async Task<bool> WaitForFpgaDeviceAsync(string host, CancellationToken cancellation)
    {
        await Task.Delay(FpgaCompatibilityChecker.RestApiDelay, cancellation);
        if (await PingHostAsync())
            return true;

        OutputBox.AddLine("Waiting for device to restart...", Color.Gray, true);
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < FpgaCompatibilityChecker.RestartTimeout)
        {
            if (await PingHostAsync())
            {
                OutputBox.AddLine("Device is online, checking FPGA compatibility...", Color.Gray, true);
                return true;
            }

            await Task.Delay(TimeSpan.FromSeconds(5), cancellation);
        }

        OutputBox.AddLine("Device did not respond, skipping FPGA check", Color.Gray, true);
        return false;

        async Task<bool> PingHostAsync()
        {
            var status = await Task.Run(() => PingDevice.PingHost(host), cancellation);
            cancellation.ThrowIfCancellationRequested();
            return status == IPStatus.Success;
        }
    }

    private async Task StartFpgaUpdateAsync(string host, string? firmwareFile, List<FpgaSlot> missing, CancellationTokenSource check)
    {
        try
        {
            var (status, container) = await Task.Run(() => FpgaFileFinder.FindInstalledContainer(missing, firmwareFile), check.Token);
            check.Token.ThrowIfCancellationRequested();
            switch (status)
            {
                case FpgaContainerStatus.InstallationMissing:
                    OutputBox.AddLine("FL3X Config not found, cannot auto-update FPGA images", Color.DarkRed, true);
                    return;
                case FpgaContainerStatus.VariantsMissing:
                    OutputBox.AddLine("FL3X Config Variants folder not found", Color.DarkRed, true);
                    return;
                case FpgaContainerStatus.ContainerMissing:
                    string types = string.Join(", ", missing.Select(slot => slot.FpgaImage?.Type));
                    OutputBox.AddLine($"No matching FPGA file found for: {types}", Color.DarkRed, true);
                    return;
            }

            OutputBox.AddLine($"Found FPGA container: {Path.GetFileName(container)}", Color.Black, true);
            OutputBox.AddLine("Starting automatic FPGA update...", Color.Black, true);
            _fpgaCheck = null;
            SetTransferStateButtonText("Download");

            try
            {
                Transfer.StartTransfer(new TransferRequest(container!, "fpga/application", host, 69));
            }
            catch (Exception error)
            {
                OutputBox.AddLine($"Failed to start FPGA update: {error.Message}", Color.Red, true);
            }
        }
        catch (Exception error) when (!check.IsCancellationRequested)
        {
            OutputBox.AddLine($"Auto-update failed: {error.Message}", Color.DarkRed, true);
        }
    }
}
