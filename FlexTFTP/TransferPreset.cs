using FlexTFTP.Properties;

namespace FlexTFTP;

internal readonly record struct TransferPreset(string Address, string Path, string Port, bool AutoPath)
{
    internal static TransferPreset First
    {
        get => new(Settings.Default.Preset1Address, Settings.Default.Preset1Path, Settings.Default.Preset1Port, Settings.Default.Preset1AutoPath);
        set
        {
            Settings.Default.Preset1AutoPath = value.AutoPath;
            Settings.Default.Preset1Port = value.Port;
            Settings.Default.Preset1Path = value.Path;
            Settings.Default.Preset1Address = value.Address;
        }
    }

    internal static TransferPreset Second
    {
        get => new(Settings.Default.Preset2Address, Settings.Default.Preset2Path, Settings.Default.Preset2Port, Settings.Default.Preset2AutoPath);
        set
        {
            Settings.Default.Preset2AutoPath = value.AutoPath;
            Settings.Default.Preset2Port = value.Port;
            Settings.Default.Preset2Path = value.Path;
            Settings.Default.Preset2Address = value.Address;
        }
    }
}
