using System.IO.Pipes;
using System.Text;

namespace VibeTerminal.Core.Claude;

/// <summary>Receives hook events (one JSON line per connection) from VibeTerminal.Hook.exe.</summary>
public sealed class HookPipeServer : IDisposable
{
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();

    /// <summary>Raised on a background thread.</summary>
    public event Action<HookEvent>? EventReceived;

    public HookPipeServer(string pipeName)
    {
        _pipeName = pipeName;
        // Pre-create the first instance synchronously so clients can connect immediately.
        var first = Create();
        _ = AcceptLoop(first, _cts.Token);
    }

    private NamedPipeServerStream Create() =>
        new(_pipeName, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

    private async Task AcceptLoop(NamedPipeServerStream server, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                var connected = server;
                server = Create();
                _ = Handle(connected, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (IOException)
            {
                server.Dispose();
                server = Create();
            }
        }
        server.Dispose();
    }

    private async Task Handle(NamedPipeServerStream stream, CancellationToken ct)
    {
        await using var _ = stream;
        try
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string? line;
            while ((line = await reader.ReadLineAsync(ct).ConfigureAwait(false)) != null)
            {
                var e = HookEvent.Parse(line);
                if (e != null) EventReceived?.Invoke(e);
            }
        }
        catch (IOException) { }
        catch (OperationCanceledException) { }
    }

    public void Dispose() => _cts.Cancel();
}
