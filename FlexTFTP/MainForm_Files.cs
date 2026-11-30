using FlexTFTP.Properties;

namespace FlexTFTP;

public partial class FlexTftpForm
{
    internal void SetFilePath(string filePath)
    {
        if (filePath == _processedPath)
            return;

        _processedPath = filePath;
        try
        {
            if (filePath == _openedPath && OutputBox.PathIsKnown(filePath))
            {
                if (Settings.Default.AutoPath && TargetPathParser.GetTargetPath(filePath) is { } knownPath && knownPath != _targetPath)
                    ApplyAutoPath(knownPath);
                return;
            }

            if (!File.Exists(filePath))
            {
                if (filePath.Length > 0)
                    OutputBox.AddLine("Error: File does not exist!", Color.Red, true);
                _activeError = true;
                return;
            }

            string? parsedPath = TargetPathParser.GetTargetPath(filePath);
            string previousTargetPath = _targetPath;
            ShowSelectedFile(filePath);
            UpdateAutoPath(parsedPath, previousTargetPath);
        }
        finally
        {
            _processedPath = null;
        }

        var lockedSettings = _lockedSettingsHistory.GetEntry(_openedPath);
        if (lockedSettings != null)
            LoadLockedSettings(lockedSettings);
        else
            UnlockSettings();

        _fileWatcher.SetFile(_openedPath);
        Settings.Default.LastOpenedFile = _openedPath;
        Settings.Default.Save();
    }

    private void ShowSelectedFile(string path)
    {
        CheckTextBox(textBoxFilePath);
        _openedPath = path;
        textBoxFilePath.Text = _openedPath;
        textBoxFilePath.Select(textBoxFilePath.Text.Length, 0);
        textBoxFilePath.Focus();
        outputTextBox.Focus();

        var file = new FileInfo(path);
        OutputBox.AddLine("Opened file:");
        OutputBox.AddFilePath(_openedPath);
        OutputBox.AddLine("Size: " + Utils.GetReadableSize(file.Length));
        OutputBox.AddLine("Last Save: " + file.LastWriteTime.ToString("dd.MM.yyyy - HH:mm:ss"));
    }

    private void UpdateAutoPath(string? parsedPath, string previousTargetPath)
    {
        if (Settings.Default.AutoPath)
        {
            ApplyAutoPath(parsedPath);
        }
        else if (Settings.Default.TypeDependendAutpPath &&
            !string.IsNullOrEmpty(parsedPath) && previousTargetPath.Length > 0 &&
            Utils.GetStringBeforeSecondSlash(previousTargetPath) != Utils.GetStringBeforeSecondSlash(parsedPath))
        {
            // Changing the checkbox applies the parsed path through its CheckedChanged handler.
            SetSettingAutoPath(true);
        }
    }

    private void ApplyAutoPath(string? parsedPath)
    {
        if (parsedPath == null)
        {
            OutputBox.AddLine("Warning: Could not determine target path!", Color.Orange, true);
            SetTargetPath("");
            return;
        }

        OutputBox.Add("Auto path: ");
        OutputBox.AddLine(parsedPath, Color.Green);
        SetTargetPath(parsedPath);

        if (new FileInfo(_openedPath).Length < Settings.Default.MultiFileMinSize)
            return;

        var headers = SRecord.ReadKnownHeaders(_openedPath);
        if (headers.Count > 1)
        {
            OutputBox.AddLine("This file contains multiple flash images:");
            foreach (var header in headers)
                OutputBox.AddLine(header + " -> " + TargetPathParser.GetPathByName(header));
        }
    }
}
