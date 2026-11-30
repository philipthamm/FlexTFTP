using System.Runtime.InteropServices;
using Velopack;
using Velopack.Locators;

namespace FlexTFTP;

internal static class Program
{
    private const uint AttachParentProcess = 0xFFFFFFFF;
    private const int HideWindow = 0;

    [STAThread]
    private static int Main()
    {
        bool restarted = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("VELOPACK_RESTART"));
        var locator = new WindowsVelopackLocator(null, null);
        VelopackApp.Build().SetLocator(locator).SetAutoApplyOnStartup(false).Run();

        var updater = new Updater(locator);
        if (updater.IsInstalled)
            UserData.RestoreLegacyBackup(UserData.ConfigPath);

        string[] args = Environment.GetCommandLineArgs();
        if (args.Length > 2)
        {
            if (!AttachConsole(AttachParentProcess))
                AllocConsole();

            try
            {
                return CommandLine.Run(args[1..]);
            }
            finally
            {
                FreeConsole();
            }
        }

        ShowWindow(GetConsoleWindow(), HideWindow);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        var form = new FlexTftpForm(updater, restarted);
        Application.Run(form);

        int exitCode = form.ActiveError ? 1 : 0;
        Console.WriteLine("Exitcode: " + exitCode);
        return exitCode;
    }

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(uint processId);

    [DllImport("kernel32.dll")]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll")]
    private static extern bool FreeConsole();

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);
}
