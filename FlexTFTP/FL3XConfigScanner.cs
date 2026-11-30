namespace FlexTFTP;

internal static class FL3XConfigScanner
{
    internal static string? FindNewestInstallation() => FindNewestInstallation([
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
    ]);

    internal static string? FindNewestInstallation(IEnumerable<string> programDirectories)
    {
        Version? newestVersion = null;
        string? newestPath = null;

        foreach (string directory in programDirectories)
        {
            if (string.IsNullOrEmpty(directory))
                continue;

            string vendorDirectory = Path.Combine(directory, "StarCooperation");
            if (!Directory.Exists(vendorDirectory))
                continue;

            try
            {
                foreach (string installation in Directory.GetDirectories(vendorDirectory, "FL3X Config *"))
                {
                    string versionText = Path.GetFileName(installation).Replace("FL3X Config ", "").Trim();
                    if (Version.TryParse(versionText, out var version) && (newestVersion == null || version > newestVersion))
                    {
                        newestVersion = version;
                        newestPath = installation;
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Check the remaining installation directories.
            }
        }

        return newestPath;
    }

    internal static string? GetFpgaVariantsPath(string installPath)
    {
        string variants = Path.Combine(installPath, "Plugins", "Variants");
        return Directory.Exists(variants) ? variants : null;
    }
}
