using FlexTFTP.Properties;
using System.Diagnostics;
using System.Security.Cryptography;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace FlexTFTP;

internal enum UpdateChannel
{
    Stable,
    Beta
}

internal sealed class Updater(IVelopackLocator locator)
{
    internal const string Repository = "https://github.com/philipthamm/FlexTFTP";
    internal const string PackageId = "FlexTFTP.Desktop";
    private const string StableFeed = "win";
    private const string BetaFeed = "beta";

    internal bool IsInstalled => locator.AppId == PackageId && !locator.IsPortable &&
        locator.CurrentlyInstalledVersion is not null && locator.RootAppDir is { } root &&
        string.Equals(locator.UpdateExePath, Path.Combine(root, "Update.exe"), StringComparison.OrdinalIgnoreCase) &&
        File.Exists(locator.UpdateExePath);

    internal UpdateChannel Channel => ResolveChannel(locator.Channel, Settings.Default.UpdateChannel, Settings.Default.UpdateBetaRing);

    internal static UpdateChannel ResolveChannel(string? installedChannel, string preference, bool legacyBeta) => preference switch
    {
        nameof(UpdateChannel.Stable) => UpdateChannel.Stable,
        nameof(UpdateChannel.Beta) => UpdateChannel.Beta,
        _ when installedChannel == BetaFeed || legacyBeta => UpdateChannel.Beta,
        _ => UpdateChannel.Stable
    };

    internal UpdateManager CreateManager(UpdateChannel channel, IUpdateSource? source = null) => new(
        source ?? new GithubSource(Repository, accessToken: null, prerelease: channel == UpdateChannel.Beta),
        new UpdateOptions
        {
            ExplicitChannel = channel == UpdateChannel.Beta ? BetaFeed : StableFeed,
            AllowVersionDowngrade = channel == UpdateChannel.Stable && locator.Channel == BetaFeed
        }, locator);

    internal static bool IsForChannel(VelopackAsset asset, UpdateChannel channel)
    {
        bool beta = channel == UpdateChannel.Beta;
        return asset.PackageId == PackageId && asset.Type == VelopackAssetType.Full &&
            (beta ? asset.Version.Release.StartsWith("beta.", StringComparison.Ordinal) : !asset.Version.IsPrerelease) &&
            asset.FileName == $"{PackageId}-{asset.Version}{(beta ? "-beta" : "")}-full.nupkg";
    }

    internal async Task<VelopackAsset?> CheckAndDownloadAsync(UpdateChannel channel, CancellationToken cancellationToken)
    {
        var manager = CreateManager(channel);
        var update = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        if (update is null)
            return null;

        var package = update.TargetFullRelease;
        if (!IsForChannel(package, channel) || locator.PackagesDir is not { } directory ||
            string.IsNullOrEmpty(package.SHA256))
            throw new InvalidDataException("The update feed does not match the selected channel.");

        await manager.DownloadUpdatesAsync(update, cancelToken: cancellationToken).ConfigureAwait(false);

        // Velopack skips downloading a package that is already in its cache.
        var path = Path.Combine(directory, package.FileName);
        string hash;
        using (var stream = File.OpenRead(path))
            hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));

        if (!string.Equals(hash, package.SHA256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(path);
            throw new InvalidDataException("The update package checksum does not match the release.");
        }

        return package;
    }

    internal bool TryScheduleRestart(VelopackAsset package)
    {
        var channel = Channel;
        if (!IsInstalled || !IsForChannel(package, channel) || locator.PackagesDir is not { } directory ||
            !File.Exists(Path.Combine(directory, package.FileName)) || HasAnotherInstance())
            return false;

        CreateManager(channel).WaitExitThenApplyUpdates(package, silent: true, restart: true,
            restartArgs: Environment.GetCommandLineArgs()[1..]);
        return true;
    }

    private static bool HasAnotherInstance()
    {
        var instances = Process.GetProcessesByName("FlexTFTP");
        try
        {
            return instances.Any(process => process.Id != Environment.ProcessId);
        }
        finally
        {
            foreach (var process in instances)
                process.Dispose();
        }
    }
}
