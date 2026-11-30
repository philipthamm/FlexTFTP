using FlexTFTP.Properties;
using System.ComponentModel;
using System.Diagnostics;
using Velopack;
using Timer = System.Windows.Forms.Timer;

namespace FlexTFTP;

public partial class FlexTftpForm
{
    private static readonly TimeSpan UpdateCheckInterval = TimeSpan.FromMinutes(5);
    private Timer? _updateTimer;
    private readonly CancellationTokenSource _updateCancellation = new();
    private DateTime _nextUpdateCheck;
    private UpdateChannel? _selectedChannel;
    private VelopackAsset? _readyUpdate;
    private bool _checkSelectedChannel;
    private bool _checkingUpdates;
    private bool _settingsOpen;

    internal Updater Updater { get; } = null!;
    internal string UpdateStatus => hotInfo.Text;

    internal FlexTftpForm(Updater updater, bool restarted) : this()
    {
        Updater = updater;
        _nextUpdateCheck = restarted ? DateTime.UtcNow + UpdateCheckInterval : DateTime.MinValue;
    }

    private void StartUpdateChecks()
    {
        if (!Updater.IsInstalled)
            return;

        _updateTimer = new Timer { Interval = 1000 };
        _updateTimer.Tick += UpdateTimer_Tick;
        _updateTimer.Start();
    }

    private void StopUpdateChecks()
    {
        _updateTimer?.Dispose();
        _updateCancellation.Cancel();
        _updateCancellation.Dispose();
    }

    private void RefreshUpdateSettings()
    {
        if (!Updater.IsInstalled)
        {
            ShowUpdateStatus("Install FlexTFTP for updates");
            return;
        }

        var channel = Updater.Channel;
        if (_selectedChannel == channel)
            return;

        _checkSelectedChannel = _selectedChannel is not null;
        _selectedChannel = channel;
        _readyUpdate = null;
        ShowUpdateStatus("Check for updates");
    }

    private async void UpdateTimer_Tick(object? sender, EventArgs e)
    {
        if (_readyUpdate is not null && Settings.Default.UpdateEnabled && Settings.Default.AutoUpdate)
        {
            RestartForUpdate();
            return;
        }

        if (_checkSelectedChannel || (Settings.Default.UpdateEnabled && DateTime.UtcNow >= _nextUpdateCheck))
            await CheckForUpdatesAsync();
    }

    private async Task CheckForUpdatesAsync()
    {
        if (_checkingUpdates)
            return;

        _checkingUpdates = true;
        _checkSelectedChannel = false;
        _nextUpdateCheck = DateTime.UtcNow + UpdateCheckInterval;
        var cancellation = _updateCancellation.Token;
        var channel = Updater.Channel;
        _readyUpdate = null;
        ShowUpdateStatus($"Checking {channel} for updates…", clickable: false);

        try
        {
            var package = await Updater.CheckAndDownloadAsync(channel, cancellation);
            if (cancellation.IsCancellationRequested || channel != Updater.Channel)
                return;

            _readyUpdate = package;
            ShowUpdateStatus(package is null
                ? $"No {channel} update · Check again"
                : $"v{package.Version} ready · Restart to update");
        }
        catch (Exception error)
        {
            if (cancellation.IsCancellationRequested || channel != Updater.Channel)
                return;

            Trace.TraceWarning("Check for FlexTFTP updates: {0}", error.Message);
            ShowUpdateStatus("Update check failed · Try again");
        }
        finally
        {
            _checkingUpdates = false;
        }
    }

    private void RestartForUpdate()
    {
        if (_readyUpdate is not { } package || _settingsOpen || !Enabled ||
            Transfer.InProgress() || FpgaCompatibilityChecker.IsInProgress())
            return;

        try
        {
            if (Updater.TryScheduleRestart(package))
                Close();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        {
            Trace.TraceWarning("Apply FlexTFTP update: {0}", error.Message);
            _readyUpdate = null;
            ShowUpdateStatus("Could not start the update · Try again");
        }
    }

    private async void hotInfo_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
    {
        if (!Updater.IsInstalled)
        {
            try
            {
                Process.Start(new ProcessStartInfo(Updater.Repository + "/releases") { UseShellExecute = true })?.Dispose();
            }
            catch (Win32Exception error)
            {
                Trace.TraceWarning("Open FlexTFTP releases: {0}", error.Message);
                ShowUpdateStatus("Could not open releases · Try again");
            }
        }
        else if (_readyUpdate is not null)
        {
            RestartForUpdate();
        }
        else
        {
            await CheckForUpdatesAsync();
        }
    }

    private void ShowUpdateStatus(string text, bool clickable = true)
    {
        hotInfo.Text = text;
        hotInfo.Enabled = clickable;
        hotInfo.Visible = true;
    }
}
