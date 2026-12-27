using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Streams a file to a ClamAV daemon with its INSTREAM command.</summary>
internal sealed class ClamAvScanner(MalwareScanSettings settings, TimeProvider clock) : IMalwareScanner
{
    private const string SCAN_COMMAND = "zINSTREAM\0";
    private const string CLEAN_REPLY = "OK";
    private const string FOUND_REPLY = "FOUND";
    private const string SIZE_LIMIT_REPLY = "size limit exceeded";
    private const string ERROR_REPLY = "ERROR";

    /// <summary>What names a finding that says only that a file is over one of the daemon's scan limits.</summary>
    private const string SCAN_LIMIT_FINDING = "Heuristics.Limits.Exceeded";

    private const int CHUNK_SIZE = 81_920;
    private const int MAX_REPLY_LENGTH = 1024;

    /// <summary>The longest that sending a file may take, and the longest the daemon may take over a file it has.</summary>
    private static readonly TimeSpan SCAN_TIMEOUT = TimeSpan.FromMinutes(4);

    /// <summary>The longest the daemon may take to accept a connection, or to answer a <see cref="Check" />.</summary>
    private static readonly TimeSpan ANSWER_TIMEOUT = TimeSpan.FromSeconds(5);

    /// <summary>Whether the daemon is there; it says so even while it cannot scan.</summary>
    private static readonly Check PING = new("zPING\0"u8.ToArray(), "PONG");

    /// <summary>Whether the daemon scans, asked with a stream of five clean bytes.</summary>
    private static readonly Check CLEAN_SCAN = new([.. Encoding.ASCII.GetBytes(SCAN_COMMAND), 0, 0, 0, 5, .. "clean"u8, 0, 0, 0, 0], "stream: OK");

    public async Task<ScanState> ScanAsync(Stream content, CancellationToken cancellationToken)
    {
        await RequireAsync(PING, cancellationToken);
        Answer answer = await AskAboutAsync(content, cancellationToken);
        if (StateOf(answer.Reply) is { } state)
            return state;

        if (!answer.Reply.EndsWith(ERROR_REPLY, StringComparison.Ordinal))
        {
            await RequireAsync(CLEAN_SCAN, cancellationToken);
            throw new ScanFailedException($"ClamAV scans other content, and for the file hung up, took over {SCAN_TIMEOUT.TotalMinutes} minutes or gave no usable answer: '{answer.Reply}'.");
        }

        if (!answer.IsOfWholeFile)
            throw new IOException($"ClamAV gave up before it had the whole file: '{answer.Reply}'.");

        throw new ScanFailedException($"ClamAV answered '{answer.Reply}'.");
    }

    /// <summary>What the daemon says of the content, with an empty reply when it hangs up or runs out of time.</summary>
    private async Task<Answer> AskAboutAsync(Stream content, CancellationToken cancellationToken)
    {
        using TcpClient client = await ConnectAsync(cancellationToken);
        using CancellationTokenSource limit = new(SCAN_TIMEOUT, clock);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        NetworkStream stream = client.GetStream();
        Task<string> reply = ReadReplyAsync(stream, timeout.Token);
        bool isWhole = await TrySendAsync(new Transfer(content, stream, reply), timeout.Token, cancellationToken);
        limit.CancelAfter(SCAN_TIMEOUT);
        try
        {
            return new Answer(await reply, isWhole);
        }
        catch (Exception failure) when (IsNoAnswer(failure, cancellationToken))
        {
            return new Answer(string.Empty, isWhole);
        }
    }

    /// <summary>Has the daemon pass <paramref name="check" />.</summary>
    /// <exception cref="IOException">It does not, so what failed is the daemon and no file.</exception>
    private async Task RequireAsync(Check check, CancellationToken cancellationToken)
    {
        using TcpClient client = await ConnectAsync(cancellationToken);
        using CancellationTokenSource limit = new(ANSWER_TIMEOUT, clock);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        NetworkStream stream = client.GetStream();
        string reply;
        try
        {
            await stream.WriteAsync(check.Request, timeout.Token);
            reply = await ReadReplyAsync(stream, timeout.Token);
        }
        catch (Exception failure) when (IsNoAnswer(failure, cancellationToken))
        {
            throw new IOException($"ClamAV accepts connections and does not answer '{check.Reply}' to a check.", failure);
        }

        if (reply != check.Reply)
            throw new IOException($"What accepts connections as ClamAV answers '{reply}' to a check, not '{check.Reply}'.");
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

    /// <summary>Sends the content to the daemon for as long as it listens; whether it took all of it.</summary>
    /// <exception cref="TimeoutException">The content was not read in time.</exception>
    private async Task<bool> TrySendAsync(Transfer transfer, CancellationToken timeout, CancellationToken stopping)
    {
        (Stream content, Stream daemon, Task reply) = transfer;
        bool isListening = await TryWriteAsync(daemon, Encoding.ASCII.GetBytes(SCAN_COMMAND), timeout);
        byte[] chunk = new byte[sizeof(int) + CHUNK_SIZE];
        int length = CHUNK_SIZE;
        while (isListening && length > 0 && !reply.IsCompleted)
        {
            try
            {
                length = await clock.AskStorageAsync(token => content.ReadAsync(chunk.AsMemory(sizeof(int)), token).AsTask(), timeout);
            }
            catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
            {
                throw new TimeoutException($"The content was not read within {SCAN_TIMEOUT}.");
            }

            BinaryPrimitives.WriteInt32BigEndian(chunk, length);
            isListening = await TryWriteAsync(daemon, chunk.AsMemory(0, sizeof(int) + length), timeout);
        }

        return isListening && length == 0;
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

    /// <summary>What the reply says of the file; null when it does not say.</summary>
    private static ScanState? StateOf(string reply)
    {
        if (reply.Contains(SIZE_LIMIT_REPLY, StringComparison.OrdinalIgnoreCase))
            return ScanState.Unscannable;

        if (reply.EndsWith(FOUND_REPLY, StringComparison.Ordinal))
            return reply.Contains(SCAN_LIMIT_FINDING, StringComparison.Ordinal) ? ScanState.Unscannable : ScanState.Infected;

        return reply.EndsWith(CLEAN_REPLY, StringComparison.Ordinal) ? ScanState.Ready : null;
    }

    /// <summary>What the daemon said of a file, and whether it had all of it by then.</summary>
    private readonly record struct Answer(string Reply, bool IsOfWholeFile);

    /// <summary>A request without a file, and the reply of a daemon that passes.</summary>
    private readonly record struct Check(byte[] Request, string Reply);

    private readonly record struct Transfer(Stream Content, Stream Daemon, Task Reply);
}
