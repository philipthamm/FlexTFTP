using System.Text.RegularExpressions;

namespace FlexTFTP;

internal enum FpgaContainerStatus
{
    Found,
    InstallationMissing,
    VariantsMissing,
    ContainerMissing
}

internal static partial class FpgaFileFinder
{
    internal static (FpgaContainerStatus Status, string? File) FindInstalledContainer(
        IReadOnlyList<FpgaSlot> required, string? firmwareFile, Action? onSearch = null)
    {
        var installation = FL3XConfigScanner.FindNewestInstallation();
        if (installation == null)
            return (FpgaContainerStatus.InstallationMissing, null);

        var variants = FL3XConfigScanner.GetFpgaVariantsPath(installation);
        if (variants == null)
            return (FpgaContainerStatus.VariantsMissing, null);

        onSearch?.Invoke();
        var container = FindContainerFile(required, firmwareFile, variants);
        return (container == null ? FpgaContainerStatus.ContainerMissing : FpgaContainerStatus.Found, container);
    }

    internal static string? FindContainerFile(IReadOnlyList<FpgaSlot> required, string? firmwareFile, string variants)
    {
        if (required.Count == 0)
            return null;

        var requiredTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var requiredVersions = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase);
        foreach (var slot in required)
        {
            if (slot.FpgaImage?.Type is not { Length: > 0 } type)
                continue;

            requiredTypes.Add(type);
            if (Version.TryParse(slot.FpgaImage.Version, out var version))
                requiredVersions[type] = version;
        }

        foreach (var directory in GetSearchDirectories(firmwareFile, variants))
        {
            string? container = SearchDirectory(directory, requiredTypes, requiredVersions);
            if (container != null)
                return container;
        }

        return null;
    }

    private static IEnumerable<string> GetSearchDirectories(string? firmwareFile, string variants)
    {
        if (File.Exists(firmwareFile) && Path.GetDirectoryName(firmwareFile) is { Length: > 0 } firmwareDirectory)
        {
            yield return firmwareDirectory;

            // FL3X project builds can put the S19 file under project/compie.
            int projectIndex = firmwareDirectory.Replace('\\', '/').LastIndexOf("/project/compie", StringComparison.OrdinalIgnoreCase);
            if (projectIndex > 0)
                yield return firmwareDirectory[..projectIndex];
        }

        yield return variants;
    }

    private static string? SearchDirectory(string directory, HashSet<string> requiredTypes, Dictionary<string, Version> requiredVersions)
    {
        if (!Directory.Exists(directory))
            return null;

        try
        {
            foreach (string file in Directory.GetFiles(directory, "*.fpga*"))
            {
                var images = ParseImages(Path.GetFileNameWithoutExtension(file));
                if (images.Count == 0 || !requiredTypes.IsSubsetOf(images.Select(image => image.Type)))
                    continue;

                bool hasOlderVersion = images.Any(image => image.Version != null &&
                    requiredVersions.TryGetValue(image.Type, out var requiredVersion) && image.Version < requiredVersion);
                if (!hasOlderVersion)
                    return file;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Search the next directory if this one cannot be read.
        }

        return null;
    }

    private static List<(string Type, Version? Version)> ParseImages(string filename)
    {
        string types = TypePattern().Match(filename).Groups[1].Value;
        var versions = VersionPattern().Matches(filename);
        var images = new List<(string, Version?)>();

        for (int offset = 0, index = 0; offset + 4 <= types.Length; offset += 4, index++)
        {
            Version? version = null;
            if (index < versions.Count)
                Version.TryParse(versions[index].Groups[1].Value, out version);

            images.Add(("0x" + types.Substring(offset, 4), version));
        }

        return images;
    }

    [GeneratedRegex(@"0x([0-9A-Fa-f]+)", RegexOptions.IgnoreCase)]
    private static partial Regex TypePattern();

    [GeneratedRegex(@"v(\d+\.\d+\.\d+\.\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex VersionPattern();
}
