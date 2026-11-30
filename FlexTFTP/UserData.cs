using System.Configuration;
using System.Diagnostics;

namespace FlexTFTP;

internal static class UserData
{
    internal static string ConfigPath => ConfigurationManager
        .OpenExeConfiguration(ConfigurationUserLevel.PerUserRoamingAndLocal).FilePath;

    private static DirectoryInfo SettingsRoot(string configPath) =>
        new FileInfo(configPath).Directory!.Parent!.Parent!;

    internal static void RestoreLegacyBackup(string configPath)
    {
        if (File.Exists(configPath))
            return;

        try
        {
            var root = SettingsRoot(configPath);
            var fileName = Path.GetFileName(configPath);
            if (!File.Exists(Path.Combine(root.FullName, fileName)))
                return;

            var destination = Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
            foreach (var file in root.EnumerateFiles(fileName + ".*").Append(new FileInfo(Path.Combine(root.FullName, fileName))))
            {
                var target = Path.Combine(destination.FullName, file.Name);
                if (!File.Exists(target))
                    file.CopyTo(target);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Restore FlexTFTP settings: {0}", error.Message);
        }
    }

    internal static void Backup(string configPath)
    {
        try
        {
            var root = SettingsRoot(configPath);
            var directory = new FileInfo(configPath).Directory!;
            foreach (var file in directory.EnumerateFiles())
                file.CopyTo(Path.Combine(root.FullName, file.Name), overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Back up FlexTFTP settings: {0}", error.Message);
        }
    }
}
