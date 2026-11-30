using System.Net.Http;
using Newtonsoft.Json;

namespace FlexTFTP;

internal sealed record FpgaImage(string? Type, string? Version);
internal sealed record FpgaSlot(int Id, FpgaImage? FpgaImage);

internal static class FpgaCompatibilityChecker
{
    internal static readonly TimeSpan RestartTimeout = TimeSpan.FromSeconds(150);
    internal static readonly TimeSpan RestApiDelay = TimeSpan.FromSeconds(1);

    internal static async Task<List<FpgaSlot>?> FindMissingImagesAsync(
        string host,
        Action? reportMissingRequirements = null,
        Action<string>? reportReadError = null,
        CancellationToken cancellation = default)
    {
        var required = await ReadAsync(host, "/api/project", ParseRequirements, "required", reportReadError, cancellation);
        if (required is not { Count: > 0 })
        {
            reportMissingRequirements?.Invoke();
            return null;
        }

        var loaded = await ReadAsync(host, "/api/device/fpga", JsonConvert.DeserializeObject<List<FpgaSlot>>,
            "loaded", reportReadError, cancellation);

        return loaded is { Count: > 0 } ? FindMissingImages(required, loaded) : null;
    }

    private static async Task<T?> ReadAsync<T>(
        string host, string path, Func<string, T?> parse, string imageKind,
        Action<string>? reportReadError, CancellationToken cancellation) where T : class
    {
        cancellation.ThrowIfCancellationRequested();
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.Add("user-agent", "FlexTFTP");
            string json = await client.GetStringAsync($"http://{host}{path}", cancellation);
            cancellation.ThrowIfCancellationRequested();
            return parse(json);
        }
        catch (Exception error) when (!cancellation.IsCancellationRequested)
        {
            reportReadError?.Invoke($"Failed to get {imageKind} FPGAs: {error.Message}");
            return null;
        }
    }

    internal static List<FpgaSlot>? ParseRequirements(string json) =>
        JsonConvert.DeserializeObject<ProjectResponse>(json)?.Config?.Devices?.SelectMany(device => device.Fpgas ?? []).ToList();

    internal static List<FpgaSlot> FindMissingImages(IReadOnlyList<FpgaSlot> required, IReadOnlyList<FpgaSlot> loaded)
    {
        var missing = new List<FpgaSlot>();
        foreach (var requirement in required)
        {
            var image = requirement.FpgaImage;
            if (image?.Type == "0x0000")
                continue;

            var current = loaded.FirstOrDefault(slot => slot.Id == requirement.Id);
            if (current == null || current.FpgaImage?.Type != image?.Type ||
                (image?.Version != "0.0.0.0" && IsOlder(current.FpgaImage?.Version, image?.Version)))
                missing.Add(requirement);
        }

        return missing;
    }

    private static bool IsOlder(string? loaded, string? required)
    {
        if (string.IsNullOrEmpty(required))
            return false;
        if (string.IsNullOrEmpty(loaded))
            return true;
        if (Version.TryParse(loaded, out var loadedVersion) && Version.TryParse(required, out var requiredVersion))
            return loadedVersion < requiredVersion;

        return string.Compare(loaded, required, StringComparison.OrdinalIgnoreCase) < 0;
    }

    private sealed record ProjectResponse(ConfigData? Config);
    private sealed record ConfigData(List<DeviceConfig>? Devices);
    private sealed record DeviceConfig(List<FpgaSlot>? Fpgas);
}
