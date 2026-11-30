using System.Drawing;
using System.Windows.Forms;
using FlexTFTP;
using NUnit.Framework;

namespace Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public sealed class DesktopHistoryTests
{
    [Test]
    public void PreservesLinkFormattingAndReloadsSavedHistory()
    {
        var directory = Directory.CreateTempSubdirectory("flextftp-history-");
        try
        {
            using var form = new FlexTftpForm();
            var text = (RichTextBox)form.Controls.Find("outputTextBox", searchAllChildren: true).Single();
            using var output = new OutputBox(form, text);

            string file = Path.Combine(directory.FullName, "firmware.s19");
            string history = Path.Combine(directory.FullName, "user.config");
            File.WriteAllText(file, "");
            File.WriteAllLines(Path.Combine(directory.FullName, "alias.flextftp"), ["old alias", "Bench firmware"]);

            output.AddLine("Startup");
            output.ClearOnNextWrite();
            output.AddLine("Opened file:");
            output.AddFilePath(file);
            string originalText = text.Text;
            output.SaveFile(history);

            Assert.That(File.ReadAllLines(history + ".index.conf"), Is.EqualTo(new[] { file + "|firmware.s19 'Bench firmware'" }));
            output.Clear();
            output.LoadFile(history);

            Assert.That(text.Text, Is.EqualTo(originalText));
            Assert.That(text.Text, Does.Not.Contain("Startup"));
            Assert.That(output.PathIsKnown(file), Is.True);
            text.Select(text.Text.IndexOf("[1]", StringComparison.Ordinal), 3);
            Assert.That(text.SelectionColor.ToArgb(), Is.EqualTo(Color.Blue.ToArgb()));
            Assert.That(text.SelectionFont?.Underline, Is.True);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public void RetainsLegacyLockedSettingsAndAutocompleteFiles()
    {
        var directory = Directory.CreateTempSubdirectory("flextftp-legacy-");
        try
        {
            string history = Path.Combine(directory.FullName, "locks.conf");
            const string entry = @"C:\Firmware\image.s19|cpu/application|192.168.1.10|69|True";
            File.WriteAllLines(history, [entry]);

            var locks = new LockedSettingsHistory();
            locks.LoadFile(history);
            Assert.That(locks.GetEntry(@"C:\Firmware\image.s19"),
                Is.EqualTo(new LockedSettings(@"C:\Firmware\image.s19", "cpu/application", "192.168.1.10", "69", true)));
            locks.SaveFile(history);
            Assert.That(File.ReadAllLines(history), Is.EqualTo(new[] { entry }));

            string paths = Path.Combine(directory.FullName, "paths.conf");
            File.WriteAllLines(paths, ["fpga/application", "cpu/Application"]);
            using var addressBox = new TextBox();
            var autocomplete = new AutoCompleteList(addressBox);
            autocomplete.AddEntry("cpu/application");
            autocomplete.LoadFile(paths);
            autocomplete.AddEntry("fpga/application");
            autocomplete.SaveFile(paths);
            Assert.That(File.ReadAllLines(paths), Is.EqualTo(new[] { "cpu/application", "fpga/application", "cpu/Application" }));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
