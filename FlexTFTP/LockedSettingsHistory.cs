namespace FlexTFTP;

internal sealed record LockedSettings(string Path, string TargetPath, string Ip, string Port, bool AutoPath);

internal sealed class LockedSettingsHistory
{
    private readonly Dictionary<string, LockedSettings> _settings = new();

    internal void AddEntry(LockedSettings settings) => _settings[settings.Path] = settings;

    internal LockedSettings? GetEntry(string path) => _settings.GetValueOrDefault(path);

    internal void RemoveEntry(string path) => _settings.Remove(path);

    internal void SaveFile(string filePath) => File.WriteAllLines(filePath, _settings.Values
        .Select(settings => $"{settings.Path}|{settings.TargetPath}|{settings.Ip}|{settings.Port}|{settings.AutoPath}"));

    internal void LoadFile(string filePath)
    {
        if (!File.Exists(filePath))
            return;

        foreach (var line in File.ReadLines(filePath))
        {
            var fields = line.Split('|');
            if (fields.Length >= 5 && bool.TryParse(fields[4], out bool autoPath))
                AddEntry(new LockedSettings(fields[0], fields[1], fields[2], fields[3], autoPath));
        }
    }
}
