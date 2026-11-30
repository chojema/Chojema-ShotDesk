using System.IO.Pipes;
using System.Text;
using ShotDesk.Core.Platform;

namespace ShotDesk.Core.Platform;

public sealed class NamedPipeSingleInstanceGuard : ISingleInstanceGuard
{
    private readonly string _pipeName;
    private readonly Mutex _mutex;
    private CancellationTokenSource? _cts;
    private Task? _listenerTask;
    private bool _disposed;

    public NamedPipeSingleInstanceGuard(string appId = "ChojemaShotDesk.SingleInstance")
    {
        _pipeName = $"{appId}.Pipe";
        // Unix "Local\" mutexes are per login session, so Finder- and Terminal-launched copies would both become primary.
        string scope = OperatingSystem.IsWindows() ? "Local" : "Global";
        _mutex = new Mutex(initiallyOwned: true, name: $@"{scope}\{appId}.Mutex", out bool createdNew);
        IsPrimaryInstance = createdNew;
    }

    public bool IsPrimaryInstance { get; }
    public event EventHandler<string>? ActivationRequested;

    public void StartListening()
    {
        if (!IsPrimaryInstance || _listenerTask is not null)
            return;

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _listenerTask = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        _pipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);

                    await server.WaitForConnectionAsync(token);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var cmd = await reader.ReadToEndAsync(token);
                    if (!string.IsNullOrWhiteSpace(cmd))
                        ActivationRequested?.Invoke(this, cmd.Trim());
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    await Task.Delay(250, token).ConfigureAwait(false);
                }
            }
        }, token);
    }

    public async Task<bool> SignalPrimaryAsync(string command, CancellationToken ct = default)
    {
        try
        {
            await using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out, PipeOptions.Asynchronous);
            await client.ConnectAsync(1500, ct);
            await using var writer = new StreamWriter(client, Encoding.UTF8);
            await writer.WriteAsync(command);
            await writer.FlushAsync(ct);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cts?.Cancel();
        _cts?.Dispose();
        if (IsPrimaryInstance)
        {
            try { _mutex.ReleaseMutex(); } catch { /* ignore */ }
        }
        _mutex.Dispose();
    }
}
