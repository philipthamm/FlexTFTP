using FlexTFTP;
using NUnit.Framework;

namespace Tests;

[TestFixture]
public sealed class FirmwareTests
{
    [Test]
    public void ReadsTheFirstTargetAndListsKnownImagesInFileOrder()
    {
        const string distribution = "3-01050A01_distribution.s19";
        const string fallback = "3-01050A01_fallback.s19";
        string fixture = FixturePath("synthetic-multi-target.s19");

        Assert.That(TargetPathParser.GetTargetPath(fixture), Is.EqualTo("cpu/distribution"));
        Assert.That(SRecord.ReadKnownHeaders(fixture), Is.EqualTo(new[] { distribution, fallback }));

        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(file, File.ReadLines(fixture).Skip(1));
            Assert.That(TargetPathParser.GetTargetPath(file), Is.Null);
            Assert.That(SRecord.ReadKnownHeaders(file), Is.EqualTo(new[] { fallback }));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Test]
    public void MatchesRequiredSlotsByIdAndAppliesTypeAndVersionRules()
    {
        const string json = """
            {
              "config": {
                "devices": [
                  { "fpgas": [
                    { "id": 8, "fpgaImage": { "type": "0x0000" } },
                    { "id": 2, "fpgaImage": { "type": "0x2161", "version": "0.0.0.0" } }
                  ] },
                  {},
                  { "fpgas": [
                    { "id": 3, "fpgaImage": { "type": "0x2161", "version": "1.2.0.0" } },
                    { "id": 6, "fpgaImage": { "type": "0x2161", "version": "1.2.0.0" } },
                    { "id": 1, "fpgaImage": { "type": "0x2161", "version": "1.2.0.0" } },
                    { "id": 5, "fpgaImage": { "type": "0x2161", "version": "1.2.0.0" } }
                  ] }
                ]
              }
            }
            """;

        var required = FpgaCompatibilityChecker.ParseRequirements(json)!;
        FpgaSlot[] loaded = [
            new(2, new("0x2161", null)),
            new(3, new("0x2161", "1.1.0.0")),
            new(6, new("0x2161", "1.10.0.0")),
            new(1, new("0x1094", "1.3.0.0"))
        ];

        var missing = FpgaCompatibilityChecker.FindMissingImages(required, loaded);
        Assert.That(missing.Select(slot => slot.Id), Is.EqualTo(new[] { 3, 1, 5 }));
    }

    [Test]
    public void SearchesNextToFirmwareThenAboveTheProjectThenInInstalledVariants()
    {
        var root = Directory.CreateTempSubdirectory("flextftp-containers-");
        try
        {
            var build = root.CreateSubdirectory(Path.Combine("project", "compie"));
            var variants = root.CreateSubdirectory("Variants");
            string firmware = Path.Combine(build.FullName, "firmware.s19");
            File.WriteAllText(firmware, "");
            FpgaSlot[] required = [new(1, new("0x1094", "0.0.0.8")), new(2, new("0x108A", "0.0.0.6"))];

            string local = Path.Combine(build.FullName, "0x1094108a_v0.0.0.8_v0.0.0.6.fpga");
            string project = Path.Combine(root.FullName, "0x1094108A_v0.0.0.9_v0.0.0.6.fpga2");
            string installed = Path.Combine(variants.FullName, "0x1094108A_v0.0.1.0_v0.0.1.0.fpga");
            File.WriteAllText(local, "");
            File.WriteAllText(project, "");
            File.WriteAllText(installed, "");
            File.WriteAllText(Path.Combine(build.FullName, "0x1094108A_v0.0.0.7_v0.0.0.6.fpga"), "");

            Assert.That(FpgaFileFinder.FindContainerFile(required, firmware, variants.FullName), Is.EqualTo(local));
            File.Delete(local);
            Assert.That(FpgaFileFinder.FindContainerFile(required, firmware, variants.FullName), Is.EqualTo(project));
            File.Delete(project);
            Assert.That(FpgaFileFinder.FindContainerFile(required, firmware, variants.FullName), Is.EqualTo(installed));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    internal static string FixturePath(string name) =>
        Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", name);
}
