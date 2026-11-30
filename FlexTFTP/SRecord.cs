using System.Text;

namespace FlexTFTP;

internal static class SRecord
{
    internal static string? ReadFirstHeader(string file)
    {
        using var reader = Open(file);
        return ReadHeader(reader.ReadLine());
    }

    internal static List<string> ReadKnownHeaders(string file)
    {
        using var reader = Open(file);
        var headers = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            string? header = ReadHeader(line);
            if (header != null && TargetPathParser.GetPathByName(header) != null)
                headers.Add(header);
        }

        return headers;
    }

    private static StreamReader Open(string file) =>
        new(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

    private static string? ReadHeader(string? line)
    {
        if (line == null || !line.StartsWith("S0"))
            return null;

        // Skip the record type, length, address, and trailing checksum.
        var hex = line.AsSpan(8, line.Length - 10);
        var bytes = new byte[hex.Length / 2];
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] = byte.Parse(hex.Slice(2 * i, 2), System.Globalization.NumberStyles.AllowHexSpecifier);

        return Encoding.ASCII.GetString(bytes);
    }
}
