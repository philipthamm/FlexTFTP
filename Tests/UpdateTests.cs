using FlexTFTP;
using NUnit.Framework;
using System.Text.Json;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;
using Assert = NUnit.Framework.Assert;

namespace Tests;

[TestFixture]
public sealed class UpdateTests
{
    [TestCase("win", "", false, "Stable")]
    [TestCase("beta", "", false, "Beta")]
    [TestCase("win", "", true, "Beta")]
    [TestCase("beta", "Stable", true, "Stable")]
    [TestCase("win", "Beta", false, "Beta")]
    public void FreshInstallAndSavedPreferencesSelectTheExpectedChannel(
        string installed, string preference, bool legacyBeta, string expected)
    {
        Assert.That(Updater.ResolveChannel(installed, preference, legacyBeta).ToString(), Is.EqualTo(expected));
    }

    [Test]
    public async Task SwitchesBetweenFeedsAndOnlyDowngradesFromBetaToStable()
    {
        var folder = Directory.CreateTempSubdirectory("flextftp-test-feeds-");
        try
        {
            WriteFeed(folder, "win", "5.3.0");
            WriteFeed(folder, "beta", "5.3.1-beta.5");
            var source = new SimpleFileSource(folder);

            var stable = CreateUpdater("5.3.0", "win", folder);
            var preview = await stable.CreateManager(UpdateChannel.Beta, source).CheckForUpdatesAsync();
            Assert.That(preview, Is.Not.Null);
            Assert.That(preview!.TargetFullRelease.Version.ToString(), Is.EqualTo("5.3.1-beta.5"));
            Assert.That(Updater.IsForChannel(preview.TargetFullRelease, UpdateChannel.Beta), Is.True);
            Assert.That(Updater.IsForChannel(preview.TargetFullRelease, UpdateChannel.Stable), Is.False);

            var beta = CreateUpdater("5.3.1-beta.5", "beta", folder);
            var rollback = await beta.CreateManager(UpdateChannel.Stable, source).CheckForUpdatesAsync();
            Assert.That(rollback, Is.Not.Null);
            Assert.That(rollback!.IsDowngrade, Is.True);
            Assert.That(rollback.TargetFullRelease.Version.ToString(), Is.EqualTo("5.3.0"));
            Assert.That(Updater.IsForChannel(rollback.TargetFullRelease, UpdateChannel.Stable), Is.True);

            var newerStable = CreateUpdater("5.4.0", "win", folder);
            Assert.That(await newerStable.CreateManager(UpdateChannel.Stable, source).CheckForUpdatesAsync(), Is.Null);
            Assert.That(await newerStable.CreateManager(UpdateChannel.Beta, source).CheckForUpdatesAsync(), Is.Null);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Test]
    public void RestoresLegacySettingsAndHistoryWithoutOverwritingCurrentData()
    {
        var root = Directory.CreateTempSubdirectory("flextftp-test-settings-");
        try
        {
            var config = Path.Combine(root.FullName, "installed-app", "5.2.0.0", "user.config");
            var legacyConfig = Path.Combine(root.FullName, "user.config");
            File.WriteAllText(legacyConfig, "legacy settings");
            File.WriteAllText(legacyConfig + ".text.conf", "history");

            UserData.RestoreLegacyBackup(config);
            Assert.That(File.ReadAllText(config), Is.EqualTo("legacy settings"));
            Assert.That(File.ReadAllText(config + ".text.conf"), Is.EqualTo("history"));

            File.WriteAllText(config, "installed settings");
            UserData.RestoreLegacyBackup(config);
            Assert.That(File.ReadAllText(config), Is.EqualTo("installed settings"));
            Assert.That(File.ReadAllText(legacyConfig), Is.EqualTo("legacy settings"));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static Updater CreateUpdater(string version, string channel, DirectoryInfo directory) =>
        new(new TestVelopackLocator(Updater.PackageId, version, directory.FullName, appDir: null,
            rootDir: null, updateExe: null, channel: channel));

    private static void WriteFeed(DirectoryInfo directory, string channel, string version)
    {
        var suffix = channel == "beta" ? "-beta" : "";
        var package = new
        {
            Updater.PackageId,
            Version = version,
            Type = "Full",
            FileName = $"{Updater.PackageId}-{version}{suffix}-full.nupkg"
        };
        File.WriteAllText(Path.Combine(directory.FullName, $"releases.{channel}.json"),
            JsonSerializer.Serialize(new { Assets = new[] { package } }));
    }
}
