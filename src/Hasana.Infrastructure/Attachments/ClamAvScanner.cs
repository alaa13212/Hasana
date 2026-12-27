using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Streams a file to a ClamAV daemon with its INSTREAM command.</summary>
internal sealed class ClamAvScanner(MalwareScanSettings settings, TimeProvider clock) : IMalwareScanner
{
    private const string SCAN_COMMAND = "zINSTREAM\0";
    private const string PING_COMMAND = "zPING\0";
    private const string PING_REPLY = "PONG";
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

    /// <summary>The longest the daemon may take to accept a connection, or to answer that it is there.</summary>
    private static readonly TimeSpan ANSWER_TIMEOUT = TimeSpan.FromSeconds(5);

    public async Task<ScanState> ScanAsync(Stream content, CancellationToken cancellationToken)
    {
        await RequireAnswerAsync(cancellationToken);
        using CancellationTokenSource limit = new(SCAN_TIMEOUT, clock);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        using TcpClient client = await ConnectAsync(cancellationToken);
        NetworkStream stream = client.GetStream();
        Task<string> reply = ReadReplyAsync(stream, timeout.Token);
        await SendAsync(new Transfer(content, stream, reply), timeout.Token);
        try
        {
            return StateOf(await reply);
        }
        catch (Exception failure) when (IsNoAnswer(failure, cancellationToken))
        {
            throw new ScanFailedException($"ClamAV hung up or took over {SCAN_TIMEOUT.TotalMinutes} minutes: {failure.Message}");
        }
    }

    /// <summary>Has the daemon show that it is there, without a file.</summary>
    /// <exception cref="IOException">Nothing at the address answers as ClamAV.</exception>
    private async Task RequireAnswerAsync(CancellationToken cancellationToken)
    {
        using TcpClient client = await ConnectAsync(cancellationToken);
        using CancellationTokenSource limit = new(ANSWER_TIMEOUT, clock);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        NetworkStream stream = client.GetStream();
        string reply;
        try
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes(PING_COMMAND), timeout.Token);
            reply = await ReadReplyAsync(stream, timeout.Token);
        }
        catch (Exception failure) when (IsNoAnswer(failure, cancellationToken))
        {
            throw new IOException("ClamAV accepts connections and does not answer.", failure);
        }

        if (reply != PING_REPLY)
            throw new IOException($"What answers is not ClamAV: '{reply}'.");
    }

    private async Task<TcpClient> ConnectAsync(CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = new(ANSWER_TIMEOUT, clock);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        TcpClient client = new();
        try
        {
            await client.ConnectAsync(settings.Address!.Host, settings.Address.Port, timeout.Token);
            return client;
        }
        catch (Exception failure)
        {
            client.Dispose();
            if (IsNoAnswer(failure, cancellationToken))
                throw new IOException("ClamAV accepts no connection.", failure);

            throw;
        }
    }

    /// <summary>Whether the daemon hung up, refused or ran out of time, rather than the caller stopping.</summary>
    private static bool IsNoAnswer(Exception failure, CancellationToken stopping) =>
        (failure is IOException or SocketException or OperationCanceledException) && !stopping.IsCancellationRequested;

    /// <summary>Sends the content to the daemon for as long as it listens.</summary>
    private static async Task SendAsync(Transfer transfer, CancellationToken cancellationToken)
    {
        (Stream content, Stream daemon, Task reply) = transfer;
        bool isListening = await TryWriteAsync(daemon, Encoding.ASCII.GetBytes(SCAN_COMMAND), cancellationToken);
        byte[] chunk = new byte[sizeof(int) + CHUNK_SIZE];
        int length = CHUNK_SIZE;
        while (isListening && length > 0 && !reply.IsCompleted)
        {
            length = await content.ReadAsync(chunk.AsMemory(sizeof(int)), cancellationToken);
            BinaryPrimitives.WriteInt32BigEndian(chunk, length);
            isListening = await TryWriteAsync(daemon, chunk.AsMemory(0, sizeof(int) + length), cancellationToken);
        }
    }

    /// <summary>Whether the daemon took the bytes; false once it hung up or time ran out.</summary>
    private static async Task<bool> TryWriteAsync(Stream daemon, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        try
        {
            await daemon.WriteAsync(bytes, cancellationToken);
            return true;
        }
        catch (Exception failure) when (failure is IOException or OperationCanceledException)
        {
            return false;
        }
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
            throw new ScanFailedException($"ClamAV answered '{reply}'.");

        throw new ScanFailedException($"ClamAV did not say whether the file is clean: '{reply}'.");
    }

    private readonly record struct Transfer(Stream Content, Stream Daemon, Task Reply);
}
