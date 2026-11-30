using Microsoft.WindowsAPICodePack.Taskbar;
using Timer = System.Windows.Forms.Timer;

namespace FlexTFTP;

internal sealed class FileWatcher : IDisposable
{
    private readonly FlexTftpForm _form;
    private readonly Timer _timer = new() { Interval = 1000 };
    private string? _filePath;
    private DateTime _lastSeenWrite;

    internal FileWatcher(FlexTftpForm form)
    {
        _form = form;
        _timer.Tick += CheckForChange;
    }

    internal void SetFile(string filePath)
    {
        if (_filePath == filePath)
            return;

        _filePath = filePath;
        _lastSeenWrite = File.GetLastWriteTime(filePath);
        _timer.Start();
    }

    public void Dispose() => _timer.Dispose();

    private void CheckForChange(object? sender, EventArgs e)
    {
        try
        {
            var file = new FileInfo(_filePath!);
            var modified = file.LastWriteTime;
            if (modified == _lastSeenWrite || DateTime.Now - modified <= TimeSpan.FromMilliseconds(250) || file.Length == 0)
                return;

            _lastSeenWrite = modified;
            _form.OutputBox.AddLine("File was updated. New size: " + Utils.GetReadableSize(file.Length), Color.Black, true);

            if (Form.ActiveForm != _form)
            {
                var taskbar = TaskbarManager.Instance;
                taskbar.SetProgressValue(100, 100);
                taskbar.SetProgressState(TaskbarProgressBarState.Paused);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The file may be replaced while a firmware build is in progress.
        }
    }
}
