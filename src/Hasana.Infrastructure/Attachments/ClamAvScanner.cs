using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Streams a file to a ClamAV daemon with its INSTREAM command.</summary>
internal sealed class ClamAvScanner(MalwareScanSettings settings) : IMalwareScanner
{
    private const string COMMAND = "zINSTREAM\0";
    private const string CLEAN_REPLY = "OK";
    private const string FOUND_REPLY = "FOUND";
    private const string SIZE_LIMIT_REPLY = "size limit exceeded";
    private const string ERROR_REPLY = "ERROR";

    /// <summary>What names a finding that says only that a file is over one of the daemon's scan limits.</summary>
    private const string SCAN_LIMIT_FINDING = "Heuristics.Limits.Exceeded";

    private const int CHUNK_SIZE = 81_920;
    private const int MAX_REPLY_LENGTH = 1024;

    /// <summary>The longest one scan may take.</summary>
    private static readonly TimeSpan SCAN_TIMEOUT = TimeSpan.FromMinutes(4);

    private static readonly TimeSpan CONNECT_TIMEOUT = TimeSpan.FromSeconds(5);

    public async Task<ScanState> ScanAsync(Stream content, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(SCAN_TIMEOUT);
        using TcpClient client = new();
        using (CancellationTokenSource connecting = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token))
        {
            connecting.CancelAfter(CONNECT_TIMEOUT);
            await client.ConnectAsync(settings.Address!.Host, settings.Address.Port, connecting.Token);
        }

        NetworkStream stream = client.GetStream();
        Task<string> reply = ReadReplyAsync(stream, timeout.Token);
        try
        {
            await SendAsync(new Transfer(content, stream, reply), timeout.Token);
        }
        catch (IOException)
        {
        }

        return StateOf(await reply);
    }

    /// <summary>Sends the content to the daemon.</summary>
    private static async Task SendAsync(Transfer transfer, CancellationToken cancellationToken)
    {
        (Stream content, Stream daemon, Task reply) = transfer;
        await daemon.WriteAsync(Encoding.ASCII.GetBytes(COMMAND), cancellationToken);
        byte[] chunk = new byte[sizeof(int) + CHUNK_SIZE];
        int length;
        do
        {
            length = await content.ReadAsync(chunk.AsMemory(sizeof(int)), cancellationToken);
            BinaryPrimitives.WriteInt32BigEndian(chunk, length);
            await daemon.WriteAsync(chunk.AsMemory(0, sizeof(int) + length), cancellationToken);
        } while (length > 0 && !reply.IsCompleted);
    }

    private static async Task<string> ReadReplyAsync(Stream daemon, CancellationToken cancellationToken)
    {
        byte[] reply = new byte[MAX_REPLY_LENGTH];
        int length = 0;
        while (length < reply.Length)
        {
            int read = await daemon.ReadAsync(reply.AsMemory(length), cancellationToken);
            if (read == 0)
                break;

            length += read;
            if (reply[length - 1] == 0)
                break;
        }

        return Encoding.UTF8.GetString(reply, 0, length).TrimEnd('\0', '\n');
    }

    private static ScanState StateOf(string reply)
    {
        if (reply.Contains(SIZE_LIMIT_REPLY, StringComparison.OrdinalIgnoreCase))
            return ScanState.Unscannable;

        if (reply.EndsWith(FOUND_REPLY, StringComparison.Ordinal))
            return reply.Contains(SCAN_LIMIT_FINDING, StringComparison.Ordinal) ? ScanState.Unscannable : ScanState.Infected;

        if (reply.EndsWith(CLEAN_REPLY, StringComparison.Ordinal))
            return ScanState.Ready;

        if (reply.EndsWith(ERROR_REPLY, StringComparison.Ordinal))
            throw new ScanRefusedException($"ClamAV answered '{reply}'.");

        throw new IOException($"ClamAV did not say whether the file is clean: '{reply}'.");
    }

    private readonly record struct Transfer(Stream Content, Stream Daemon, Task Reply);
}
