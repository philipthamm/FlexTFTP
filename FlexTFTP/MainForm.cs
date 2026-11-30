using FlexTFTP.Properties;
using Microsoft.WindowsAPICodePack.Taskbar;
using System.Net;

namespace FlexTFTP
{
    public partial class FlexTftpForm : Form
    {
        private string _openedPath = "";
        private string _targetPath = "";
        internal Transfer Transfer { get; private set; } = null!;
        private string? _processedPath;
        private readonly string _historyFolderPath;
        private readonly string _pathAutoCompleteHistoryFilePath;
        private readonly string _ipAutoCompleteHistoryFilePath;
        private readonly string _lockedSettingsHistoryFilePath;
        private AutoCompleteList _pathAutoCompleteList = null!;
        private AutoCompleteList _ipAutoCompleteList = null!;
        private LockedSettingsHistory _lockedSettingsHistory = null!;
        private bool _settingsLocked;
        private FileWatcher _fileWatcher = null!;
        private OnlineChecker _onlineChecker = null!;
        private IPAddress? _currentIpAddress;
        private bool _currentOnlineState;
        private bool _activeError = false;
        
        public bool ActiveError
        {
            get
            {
                return _activeError | Transfer.ActiveError;
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern short GetKeyState(Keys key);

        public FlexTftpForm()
        {
            InitializeComponent();

            DoubleBuffered = true;

            _historyFolderPath = UserData.ConfigPath;
            _pathAutoCompleteHistoryFilePath = _historyFolderPath + ".path_auto_complete.conf";
            _ipAutoCompleteHistoryFilePath = _historyFolderPath + ".address_auto_complete.conf";
            _lockedSettingsHistoryFilePath = _historyFolderPath + ".locked_settings.conf";
        }

        public void UpdateSettings()
        {
            // Online Check
            //-------------
            _currentOnlineState = false;
            if (Settings.Default.OnlineCheck)
            {
                pictureBoxOnlineState.Image = Resources.disconnected;
                _onlineChecker.Start(Settings.Default.OnlineCheckIntervalMs);
            }
            else
            {
                pictureBoxOnlineState.Image = null;
                _onlineChecker.Stop();
            }

            // Presets
            //--------
            pictureBoxPreset1.Visible = Settings.Default.PresetEnabled;
            pictureBoxPreset2.Visible = Settings.Default.PresetEnabled;
            CheckPresetActive();

            RefreshUpdateSettings();
        }

        internal OutputBox OutputBox { get; private set; } = null!;

        private void CheckTextBox(TextBox textBox)
        {
            if(textBox.ForeColor == Color.Silver)
            {
                textBox.Text = "";
                textBox.ForeColor = Color.Black;
            }
        }

        public int GetProgress()
        {
            return progressBarDownload.Value;
        }

        public void SetProgress(int value)
        {
            progressBarDownload.DisplayStyle = ProgressBarDisplayText.Percentage;
            progressBarDownload.Value = value;
        }

        public void ShowConnectScreen(bool show)
        {
            if (show)
            {
                progressBarDownload.DisplayStyle = ProgressBarDisplayText.CustomText;
                progressBarDownload.CustomText = "Connect...";
            }
            else
            {
                progressBarDownload.DisplayStyle = ProgressBarDisplayText.Percentage;
            }
        }

        public void SetTransferStateButtonText(string text)
        {
            buttonDownload.Text = text;
        }

        private void SetTargetPath(string path)
        {
            CheckTextBox(textBoxPath);

            textBoxPath.Text = path;
            _targetPath = path;
        }

        private void LockSettings()
        {
            if(_settingsLocked || string.IsNullOrEmpty(_openedPath))
            {
                return;
            }
            LockedSettings newLockedSettings = new LockedSettings(_openedPath, 
                _targetPath, textBoxAddress.Text, maskedTextBoxPort.Text, Settings.Default.AutoPath);
            _lockedSettingsHistory.AddEntry(newLockedSettings);
            pictureBox_lockSettings.Image = Resources.lock_closed;
            textBoxPath.Enabled = false;
            textBoxAddress.Enabled = false;
            maskedTextBoxPort.Enabled = false;
            autoPathCheckBox.Enabled = false;
            _settingsLocked = true;
        }

        private void UnlockSettings()
        {
            if(!_settingsLocked)
            {
                return;
            }
            _lockedSettingsHistory.RemoveEntry(_openedPath);
            pictureBox_lockSettings.Image = Resources.lock_open;
            textBoxPath.Enabled = true;
            textBoxAddress.Enabled = true;
            maskedTextBoxPort.Enabled = true;
            autoPathCheckBox.Enabled = true;
            _settingsLocked = false;
        }

        private void LoadLockedSettings(LockedSettings lockedSettings)
        {
            SetSettingAutoPath(lockedSettings.AutoPath);
            textBoxPath.Text = lockedSettings.TargetPath;
            textBoxAddress.Text = lockedSettings.Ip;
            maskedTextBoxPort.Text = lockedSettings.Port;

            LockSettings();
        }

        private void OnlineCheckerCallback(IPAddress address, bool online)
        {
            if (!Equals(address, _currentIpAddress) || _currentOnlineState == online)
                return;

            _currentOnlineState = online;
            RefreshOnlineIndicator();
        }

        private void RefreshOnlineIndicator()
        {
            if (Settings.Default.OnlineCheck)
                pictureBoxOnlineState.Image = _currentOnlineState ? Resources.connected : Resources.disconnected;
        }

        private void CheckPresetActive()
        {
            pictureBoxPreset1.Image = IsPresetActive(TransferPreset.First) ? Resources.preset1_active : Resources.preset1_inactive;
            pictureBoxPreset2.Image = IsPresetActive(TransferPreset.Second) ? Resources.preset2_active : Resources.preset2_inactive;
        }

        private bool IsPresetActive(TransferPreset preset) =>
            textBoxAddress.Text == preset.Address &&
            (preset.AutoPath || textBoxPath.Text == preset.Path) &&
            Settings.Default.AutoPath == preset.AutoPath &&
            maskedTextBoxPort.Text == preset.Port;

        private void ApplyPreset(TransferPreset preset)
        {
            if (textBoxAddress.Text != preset.Address)
                textBoxAddress.Text = preset.Address;
            if (!preset.AutoPath && textBoxPath.Text != preset.Path)
                textBoxPath.Text = preset.Path;
            if (Settings.Default.AutoPath != preset.AutoPath)
                SetSettingAutoPath(preset.AutoPath);
            if (maskedTextBoxPort.Text != preset.Port)
                maskedTextBoxPort.Text = preset.Port;

            LockSettings();
            CheckPresetActive();
        }

        private void SetSettingAutoPath(bool autoPath)
        {
            Settings.Default.AutoPath = autoPath;
            autoPathCheckBox.Checked = autoPath;
        }

        private void FlexTftpForm_Enter(object sender, EventArgs e)
        {
            
        }

        private void FlexTftpForm_Activated(object sender, EventArgs e)
        {
            var prog = TaskbarManager.Instance;
            if (!Transfer.InProgress())
            {
                prog.SetProgressValue(0, 100);
                prog.SetProgressState(TaskbarProgressBarState.NoProgress);
            }
        }
    }
}
