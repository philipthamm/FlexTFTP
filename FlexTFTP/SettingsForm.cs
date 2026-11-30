using FlexTFTP.Properties;
using System.Globalization;

namespace FlexTFTP
{
    public partial class SettingsForm : Form
    {

        private FlexTftpForm _mainForm = null!;
        public SettingsForm()
        {
            InitializeComponent();
        }

        private void buttonAbort_Click(object sender, EventArgs e)
        {
            Close();
        }

        private void buttonConfirm_Click(object sender, EventArgs e)
        {
            Settings.Default.MultiFileMinSize = Convert.ToInt32(maskedTextBoxMultiTargetFileMinSize.Text) * 1024 * 1024;
            Settings.Default.UpdateEnabled = updateCheck.Checked;
            Settings.Default.AutoUpdate = checkBoxAutoUpdate.Checked;
            if (comboBoxUpdateChannel.Enabled && comboBoxUpdateChannel.SelectedItem is UpdateChannel channel)
                Settings.Default.UpdateChannel = channel.ToString();

            Settings.Default.RestoreWindowPosition = checkBoxRestoreWindowPos.Checked;
            Settings.Default.RestoreLastOpenedFile = checkBoxRestoreLastFile.Checked;
            Settings.Default.RestoreIPAddress = checkBoxRestoreIP.Checked;
            Settings.Default.RestorePort = checkBoxRestorePort.Checked;
            Settings.Default.RestorePath = checkBoxRestorePath.Checked;
            Settings.Default.RestoreHistory = checkBoxRestoreHistory.Checked;
            Settings.Default.TypeDependendAutpPath = checkBoxRestoreAutoPath.Checked;

            Settings.Default.TransferRetryCount = Convert.ToInt32(maskedTextBoxTransferRetryCount.Text);
            Settings.Default.TransferTimeoutSec = Convert.ToInt32(maskedTextBoxTransferRetryTimeout.Text);
            Settings.Default.AutoForce = checkBoxAutoForce.Checked;

            Settings.Default.OnlineCheck = checkBoxOnlineCheck.Checked;
            Settings.Default.OnlineCheckIntervalMs = Convert.ToInt32(maskedTextBoxOnlineCheckInterval.Text);

            Settings.Default.ShowFullPath = checkBoxShowFullFilePath.Checked;
            Settings.Default.CheckFpgaCompatibility = checkBoxCheckFpgaCompatibility.Checked;
            Settings.Default.AutoFpgaUpdate = checkBoxAutoFpgaUpdate.Checked;

            // Presets
            //--------
            Settings.Default.PresetEnabled = checkBoxEnablePresets.Checked;

            TransferPreset.First = new(textBoxPreset1Address.Text, textBoxPreset1Path.Text,
                maskedTextBoxPreset1Port.Text, checkBoxPreset1AutoPath.Checked);
            TransferPreset.Second = new(textBoxPreset2Address.Text, textBoxPreset2Path.Text,
                maskedTextBoxPreset2Port.Text, checkBoxPreset2AutoPath.Checked);

            Settings.Default.Save();

            Close();
        }

        private void SettingsForm_Load(object sender, EventArgs e)
        {
            _mainForm = (FlexTftpForm)Owner!;

            maskedTextBoxMultiTargetFileMinSize.Text = Math.Round((Settings.Default.MultiFileMinSize / 1024D / 1024D), 0).ToString(CultureInfo.InvariantCulture);
            updateCheck.Checked = Settings.Default.UpdateEnabled;
            checkBoxAutoUpdate.Checked = Settings.Default.AutoUpdate;
            var updater = _mainForm.Updater;
            comboBoxUpdateChannel.Items.AddRange([UpdateChannel.Stable, UpdateChannel.Beta]);
            comboBoxUpdateChannel.SelectedItem = updater.Channel;
            updateCheck.Enabled = checkBoxAutoUpdate.Enabled = comboBoxUpdateChannel.Enabled = updater.IsInstalled;
            labelUpdateStatus.Text = _mainForm.UpdateStatus;
            labelCurrentVersion.Text = "Current version: " + Utils.CurrentVersionString;

            checkBoxRestoreWindowPos.Checked = Settings.Default.RestoreWindowPosition;
            checkBoxRestoreLastFile.Checked = Settings.Default.RestoreLastOpenedFile;
            checkBoxRestoreIP.Checked = Settings.Default.RestoreIPAddress;
            checkBoxRestorePort.Checked = Settings.Default.RestorePort;
            checkBoxRestorePath.Checked = Settings.Default.RestorePath;
            checkBoxRestoreHistory.Checked = Settings.Default.RestoreHistory;
            checkBoxRestoreAutoPath.Checked = Settings.Default.TypeDependendAutpPath;

            maskedTextBoxTransferRetryCount.Text = Settings.Default.TransferRetryCount.ToString();
            maskedTextBoxTransferRetryTimeout.Text = Settings.Default.TransferTimeoutSec.ToString();
            checkBoxAutoForce.Checked = Settings.Default.AutoForce;

            checkBoxOnlineCheck.Checked = Settings.Default.OnlineCheck;
            maskedTextBoxOnlineCheckInterval.Text = Settings.Default.OnlineCheckIntervalMs.ToString();

            checkBoxShowFullFilePath.Checked = Settings.Default.ShowFullPath;
            checkBoxCheckFpgaCompatibility.Checked = Settings.Default.CheckFpgaCompatibility;
            checkBoxAutoFpgaUpdate.Checked = Settings.Default.AutoFpgaUpdate;

            // Presets
            //--------
            checkBoxEnablePresets.Checked = Settings.Default.PresetEnabled;

            var first = TransferPreset.First;
            checkBoxPreset1AutoPath.Checked = first.AutoPath;
            maskedTextBoxPreset1Port.Text = first.Port;
            textBoxPreset1Path.Text = first.Path;
            textBoxPreset1Address.Text = first.Address;

            var second = TransferPreset.Second;
            checkBoxPreset2AutoPath.Checked = second.AutoPath;
            maskedTextBoxPreset2Port.Text = second.Port;
            textBoxPreset2Path.Text = second.Path;
            textBoxPreset2Address.Text = second.Address;

            groupBoxPreset1.Enabled = checkBoxEnablePresets.Checked;
            groupBoxPreset2.Enabled = checkBoxEnablePresets.Checked;

            // Session statistics
            //-------------------

            // Transfered bytes
            string readableSize = Utils.GetReadableSize(_mainForm.Transfer.TransferTotalKiloByte * 1024);
            labelSessionStatisticsBytes.Text = readableSize + " transfered";

            // Seconds taken to transfer
            string readableTime = Utils.GetReadableTime(_mainForm.Transfer.TransferTotalTimeSec);
            labelSessionStatisticsTime.Text = readableTime + " h taken";

            // Show this window centered inside parent form
            Location = new Point(
                _mainForm.Left + (_mainForm.Width / 2) - (Width / 2),
                _mainForm.Top + (_mainForm.Height / 2) - (Height / 2));
        }

        private void SettingsForm_FormClosed(object sender, FormClosedEventArgs e)
        {
            _mainForm.UpdateSettings();
        }

        private void maskedTextBoxOnlineCheckInterval_MaskInputRejected(object sender, MaskInputRejectedEventArgs e)
        {

        }

        private void checkBoxEnablePresets_CheckedChanged(object sender, EventArgs e)
        {
            groupBoxPreset1.Enabled = checkBoxEnablePresets.Checked;
            groupBoxPreset2.Enabled = checkBoxEnablePresets.Checked;
        }
    }
}
