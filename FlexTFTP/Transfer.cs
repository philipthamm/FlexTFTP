using System.Diagnostics;
using System.Net.Sockets;
using FlexTFTP.Properties;
using Microsoft.WindowsAPICodePack.Taskbar;
using Tftp.Net;

namespace FlexTFTP;

internal sealed class Transfer(FlexTftpForm? form = null) : IDisposable
{
    // GUI callbacks are posted to the form. The CLI polls the same completion on its main thread.
    private Upload? _upload;

    internal long LastFileSize { get; private set; }
    internal int Percentage => _upload is { } upload ? Volatile.Read(ref upload.Percentage) : 0;
    internal string LastError { get; private set; } = "";
    internal bool ActiveError { get; private set; }
    internal long TransferTotalTimeSec { get; set; }
    internal long TransferTotalKiloByte { get; set; }

    internal bool InProgress() => _upload != null;

    internal bool ToggleState(TransferRequest request) =>
        InProgress() ? StopTransfer() : StartTransfer(request);

    internal bool StartTransfer(TransferRequest request)
    {
        if (InProgress())
            return false;

        form?.CancelFpgaCheck();
        if (!File.Exists(request.File))
            return FailToStart("Error: File does not exist!");

        TftpClient client;
        try
        {
            client = new TftpClient(request.Host, request.Port);
        }
        catch (Exception error) when (error is ArgumentException or SocketException)
        {
            return FailToStart("Error: Invalid host address!");
        }

        FileStream? stream = null;
        try
        {
            stream = OpenSnapshot(request.File);
            LastFileSize = stream.Length;
            var connection = client.Upload(request.Path);
            var upload = new Upload(request, connection, stream, LastFileSize);
            _upload = upload;
            connection.RetryCount = Settings.Default.TransferRetryCount;
            connection.RetryTimeout = TimeSpan.FromSeconds(Settings.Default.TransferTimeoutSec);
            connection.OnProgress += (_, progress) => ReportProgress(upload, progress);
            connection.OnFinished += _ => ReportCompletion(upload, null);
            connection.OnError += (_, error) => ReportCompletion(upload, error);
            connection.Start(stream);

            if (form != null)
            {
                form.SetProgress(1);
                var taskbar = TaskbarManager.Instance;
                taskbar.SetProgressState(TaskbarProgressBarState.Normal);
                taskbar.SetProgressValue(1, 100);
                form.ShowConnectScreen(true);
            }
        }
        catch (Exception)
        {
            if (_upload == null)
                stream?.Dispose();
            return FailToStart("Error: Can not open file!");
        }

        form?.OutputBox.AddLine($"Transfer started ({request.Host})", Color.Black, true);
        form?.SetTransferStateButtonText("Cancel");
        ActiveError = false;
        return true;
    }

    private FileStream OpenSnapshot(string file)
    {
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var snapshot = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.DeleteOnClose);
        try
        {
#if DEBUG
            form?.OutputBox.AddLine("[DEBUG] Created temp file: " + path, Color.Gray, true);
#endif
            using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            source.CopyTo(snapshot);
            snapshot.Position = 0;
            return snapshot;
        }
        catch
        {
            snapshot.Dispose();
            throw;
        }
    }

    internal bool StopTransfer()
    {
        if (_upload is not { } upload)
            return false;

        _upload = null;
        CloseUpload(upload, cancel: true);
        ShowIdle();
        return true;
    }

    public void Dispose()
    {
        if (_upload is not { } upload)
            return;

        _upload = null;
        CloseUpload(upload, cancel: true);
    }

    private static void CloseUpload(Upload upload, bool cancel)
    {
        try
        {
            if (cancel)
                upload.Connection.Cancel(TftpErrorPacket.NoSuchUser);
        }
        catch (Exception error) when (error is SocketException or ObjectDisposedException)
        {
            Trace.TraceWarning("Cancel TFTP upload: {0}", error.Message);
        }
        finally
        {
            using (upload.Stream)
                upload.Connection.Dispose();
        }
    }

    private bool FailToStart(string message)
    {
        ActiveError = true;
        form?.OutputBox.AddLine(message, Color.Red, true);
        if (!StopTransfer())
            ShowIdle();
        return false;
    }

    private void ShowIdle()
    {
        if (form == null)
            return;

        form.ShowConnectScreen(false);
        form.SetProgress(0);
        TaskbarManager.Instance.SetProgressState(TaskbarProgressBarState.NoProgress);
        form.SetTransferStateButtonText("Download");
    }

    private void ReportProgress(Upload upload, TftpTransferProgress progress)
    {
        int percentage = upload.Size == 0 ? 100 : Math.Max(1, Convert.ToInt32(progress.TransferredBytes / (double)upload.Size * 100));
        Volatile.Write(ref upload.Percentage, percentage);

        if (form != null && Interlocked.Exchange(ref upload.ProgressQueued, 1) == 0)
        {
            PostToForm(upload, () =>
            {
                Volatile.Write(ref upload.ProgressQueued, 0);
                ShowProgress(Volatile.Read(ref upload.Percentage));
            });
        }
    }

    private void ShowProgress(int percentage)
    {
        if (form == null || form.GetProgress() == percentage)
            return;

        form.ShowConnectScreen(false);
        form.SetProgress(percentage);
        form.SetProgress(percentage is > 0 and < 100 ? percentage - 1 : percentage);
        TaskbarManager.Instance.SetProgressValue(percentage, 100);
    }

    private void ReportCompletion(Upload upload, TftpTransferError? error)
    {
        if (upload.Completion.TrySetResult(error))
            PostToForm(upload, ProcessCompletion);
    }

    private void PostToForm(Upload upload, Action action)
    {
        if (form == null || !form.IsHandleCreated)
            return;

        try
        {
            form.BeginInvoke(() =>
            {
                if (!form.IsDisposed && _upload == upload)
                    action();
            });
        }
        catch (InvalidOperationException) when (!form.IsHandleCreated || form.IsDisposed)
        {
            // The form closed while the protocol callback was being posted.
        }
    }

    internal void ProcessCompletion()
    {
        if (_upload is not { } upload || !upload.Completion.Task.IsCompletedSuccessfully)
            return;

        var error = upload.Completion.Task.Result;
        if (error != null)
        {
            ActiveError = true;
            StopTransfer();
            ReportFailure(upload.Request, error);
            return;
        }

        var elapsed = DateTime.UtcNow - upload.Started;
        double speed = Math.Round(upload.Size / 1024D / 1024D / elapsed.TotalSeconds, 2);
        form?.OutputBox.AddLine($"Finished in {Math.Round(elapsed.TotalSeconds)}s ({speed}MB/s)", Color.Green, true);
        TransferTotalTimeSec += (int)Math.Round(elapsed.TotalSeconds);
        TransferTotalKiloByte += (int)(upload.Size / 1024);
        ActiveError = false;
        _upload = null;
        CloseUpload(upload, cancel: false);
        ShowIdle();

        if (form != null && Settings.Default.CheckFpgaCompatibility &&
            upload.Request.File.EndsWith(".s19", StringComparison.OrdinalIgnoreCase))
            form.StartFpgaCheck(upload.Request.Host, upload.Request.File);
    }

    private void ReportFailure(TransferRequest request, TftpTransferError error)
    {
        string response = error.ToString() ?? "";
        if ((request.Path.StartsWith("cpu") || request.Path.StartsWith("ram")) &&
            request.File.EndsWith(".s19") && Settings.Default.AutoForce &&
            !request.Path.Contains("-force") && response.Contains("Invalid device type"))
        {
            form?.OutputBox.AddLine("Failed. Retry with '-force' option", Color.Orange, true);
            StartTransfer(request with { Path = request.Path + " -force" });
            return;
        }

        LastError = ErrorMessageTranslator.TranslateError(response);
        form?.OutputBox.AddLine("Failed: " + LastError, Color.Red, true);
    }

    private sealed class Upload(TransferRequest request, ITftpTransfer connection, FileStream stream, long size)
    {
        internal TransferRequest Request { get; } = request;
        internal ITftpTransfer Connection { get; } = connection;
        internal FileStream Stream { get; } = stream;
        internal long Size { get; } = size;
        internal DateTime Started { get; } = DateTime.UtcNow;
        internal TaskCompletionSource<TftpTransferError?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Percentage;
        internal int ProgressQueued;
    }
}
