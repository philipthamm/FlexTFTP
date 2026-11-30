using System.Runtime.InteropServices;

namespace FlexTFTP;

internal static class Utils
{
    private const int WmVscroll = 0x115;
    private const int SbBottom = 7;

    internal static bool ConsoleColors { get; set; }
    internal static string CurrentVersionString => "v" + Application.ProductVersion.Split('+')[0];

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    internal static void ScrollToBottom(RichTextBox textBox) =>
        SendMessage(textBox.Handle, WmVscroll, (IntPtr)SbBottom, IntPtr.Zero);

    internal static string GetReadableSize(double bytes)
    {
        string[] units = [" Byte", " KB", " MB", " GB", " TB"];
        int unit = 0;
        while (bytes >= 1024 && unit < units.Length - 1)
        {
            bytes /= 1024;
            unit++;
        }

        return Math.Round(bytes, 2) + units[unit];
    }

    internal static string GetReadableTime(long seconds)
    {
        if (seconds < 0)
            return $"00:00:{seconds:D2}";

        return $"{seconds / 3600:D2}:{seconds / 60 % 60:D2}:{seconds % 60:D2}";
    }

    internal static string? GetStringBeforeSecondSlash(string input)
    {
        int firstSlash = input.IndexOf('/');
        if (firstSlash <= 0)
            return null;

        int secondSlash = input.IndexOf('/', firstSlash + 1);
        return secondSlash < 0 ? input : input[..secondSlash];
    }

    internal static void Write(string text)
    {
        if (ConsoleColors)
        {
            Console.ForegroundColor = text switch
            {
                _ when text.StartsWith("(x)") => ConsoleColor.Red,
                _ when text.StartsWith("(!)") => ConsoleColor.DarkYellow,
                _ when text.StartsWith("(+)") => ConsoleColor.Green,
                _ when text.StartsWith("(i)") => ConsoleColor.Blue,
                _ => Console.ForegroundColor
            };
        }

        Console.Write(text);
        Console.ResetColor();
    }

    internal static void WriteLine(string text)
    {
        Write(text);
        Console.WriteLine();
    }
}
