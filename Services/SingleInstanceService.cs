using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Floaty.Services;

public sealed class SingleInstanceService : IDisposable
{
    private const string PipeName = "Floaty.Viewer.Instance";
    private readonly CancellationTokenSource _cancellation = new();

    public event Action<Exception>? Error;

    public static async Task ForwardArgumentsAsync(IEnumerable<string> arguments)
    {
        var payload = JsonSerializer.Serialize(arguments.ToArray()) + Environment.NewLine;
        Exception? lastError = null;

        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                await using var client = new NamedPipeClientStream(
                    ".",
                    PipeName,
                    PipeDirection.Out,
                    PipeOptions.Asynchronous);
                await client.ConnectAsync(700);
                await using var writer = new StreamWriter(client, new UTF8Encoding(false), leaveOpen: true);
                await writer.WriteAsync(payload);
                await writer.FlushAsync();
                return;
            }
            catch (Exception exception) when (exception is IOException or TimeoutException)
            {
                lastError = exception;
                await Task.Delay(150);
            }
        }

        throw new IOException("Die Verbindung zur laufenden Floaty-Instanz ist fehlgeschlagen.", lastError);
    }

    public async Task ListenAsync(Action<IReadOnlyList<string>> onArguments)
    {
        while (!_cancellation.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(_cancellation.Token);

                using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                var line = await reader.ReadLineAsync(_cancellation.Token);
                if (line is null)
                    continue;

                var paths = JsonSerializer.Deserialize<string[]>(line)
                    ?? throw new InvalidDataException("Die IPC-Nachricht enthält keine Dateiliste.");
                onArguments(paths);
            }
            catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException)
            {
                Error?.Invoke(exception);
            }
        }
    }

    public void Dispose()
    {
        _cancellation.Cancel();
        _cancellation.Dispose();
    }
}
