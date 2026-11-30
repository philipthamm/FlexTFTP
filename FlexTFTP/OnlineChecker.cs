using System.Net;
using System.Net.NetworkInformation;

namespace FlexTFTP;

internal sealed class OnlineChecker(Action<IPAddress, bool> onResult) : IDisposable
{
    private CancellationTokenSource? _check;

    internal IPAddress? Address { get; set; }

    internal void Start(int intervalMs)
    {
        Stop();
        if (intervalMs <= 0)
            return;

        var check = new CancellationTokenSource();
        _check = check;
        _ = CheckOnlineAsync(intervalMs, check);
    }

    internal void Stop()
    {
        var previous = _check;
        _check = null;
        previous?.Cancel();
    }

    public void Dispose() => Stop();

    private async Task CheckOnlineAsync(int intervalMs, CancellationTokenSource check)
    {
        using (check)
        {
            try
            {
                while (!check.IsCancellationRequested)
                {
                    if (Address is { } address)
                    {
                        try
                        {
                            using var ping = new Ping();
                            var reply = await ping.SendPingAsync(address);
                            if (!check.IsCancellationRequested && Equals(address, Address))
                                onResult(address, reply.Status == IPStatus.Success);
                        }
                        catch (Exception error) when (error is PingException or ArgumentException)
                        {
                            // Try the same address again on the next check.
                        }
                    }

                    await Task.Delay(intervalMs, check.Token);
                }
            }
            catch (OperationCanceledException) when (check.IsCancellationRequested)
            {
            }
            finally
            {
                if (_check == check)
                    _check = null;
            }
        }
    }
}
