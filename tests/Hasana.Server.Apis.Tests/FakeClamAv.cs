using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Hasana.Server.Apis.Tests;

/// <summary>A stand-in for ClamAV's daemon on a loopback port, which answers a stream by what its text holds.</summary>
internal sealed class FakeClamAv : IDisposable
{
    public const string SETTING = "Hasana:ClamAv";

    /// <summary>Content the fake finds malware in.</summary>
    public const string INFECTED = "EICAR";

    /// <summary>The size over which the fake stops reading, says so and hangs up.</summary>
    public const int STREAM_LIMIT = 1024 * 1024;

    /// <summary>Content the fake fails to check every time.</summary>
    public const string FAILING = "BROKEN";

    /// <summary>Content the fake answers with words no ClamAV says.</summary>
    public const string GARBLED = "GARBLED";

    /// <summary>Content the fake hangs up on without an answer every time.</summary>
    public const string CRASHING = "CRASHING";

    /// <summary>Content the fake goes down on every time, for that connection and the next.</summary>
    public const string KILLING = "KILLING";

    /// <summary>Content the fake takes and never answers for.</summary>
    public const string HANGING = "HANGING";

    /// <summary>Content over a scan limit of a daemon that reports those.</summary>
    public const string OVER_SCAN_LIMIT = "DEEP";

    private const string SCAN_COMMAND = "zINSTREAM";
    private const string PING_COMMAND = "zPING";
    private const string ERROR = "stream: Can't allocate memory ERROR";
    private const string SIZE_ERROR = "INSTREAM size limit exceeded. ERROR";
    private const string SPACE_ERROR = "INSTREAM: Can't write to temporary file. ERROR";

    private readonly TaskCompletionSource _received = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly int _port;
    private TcpListener _listener = new(IPAddress.Loopback, 0);
    private bool _isRestarting;

    /// <summary>Whether it hangs up without an answer, as an unreachable daemon.</summary>
    public bool IsDown { get; set; }

    /// <summary>Whether it takes a PING and never answers it.</summary>
    public bool IsSilent { get; set; }

    /// <summary>Whether it answers a PING and never a stream.</summary>
    public bool IsStuck { get; set; }

    /// <summary>The size over which it answers a stream with an error and hangs up before the end; below <see cref="STREAM_LIMIT" /> to matter.</summary>
    public int FreeSpace { get; set; } = STREAM_LIMIT;

    /// <summary>How many PINGs and whole streams it took and never answered.</summary>
    public int Unanswered { get; private set; }

    /// <summary>How many whole streams arrived.</summary>
    public int Streams { get; private set; }

    /// <summary>How many of the next streams it fails to check.</summary>
    public int ErrorsLeft { get; set; }

    /// <summary>While set, a received stream is answered only once this completes.</summary>
    public TaskCompletionSource? Held { get; set; }

    /// <summary>Completes once a whole stream arrived.</summary>
    public Task Received => _received.Task;

    public string Address => $"127.0.0.1:{_port}";

    public FakeClamAv()
    {
        _listener.Start();
        _port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptAsync(_listener);
    }

    /// <summary>Refuses connections until <see cref="Accept" />.</summary>
    public void Refuse() => _listener.Stop();

    public void Accept()
    {
        _listener = new TcpListener(IPAddress.Loopback, _port);
        _listener.Start();
        _ = AcceptAsync(_listener);
    }

    public void Dispose() => _listener.Stop();

    private async Task AcceptAsync(TcpListener listener)
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync();
            }
            catch (Exception stopped) when (stopped is SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = AnswerAsync(client);
        }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        using (client)
        {
            if (IsDown)
                return;

            if (_isRestarting)
            {
                _isRestarting = false;
                return;
            }

            NetworkStream stream = client.GetStream();
            string command = await ReadCommandAsync(stream);
            string? reply = command switch
            {
                PING_COMMAND when IsSilent => await LeaveUnansweredAsync(stream),
                PING_COMMAND => "PONG",
                SCAN_COMMAND => await ReadContentAsync(stream) is { } content ? await ReplyToAsync(stream, Encoding.UTF8.GetString(content)) : FreeSpace < STREAM_LIMIT ? SPACE_ERROR : SIZE_ERROR,
                _ => "UNKNOWN COMMAND",
            };
            if (reply is not null)
                await stream.WriteAsync(Encoding.ASCII.GetBytes(reply + "\0"));
        }
    }

    private static async Task<string> ReadCommandAsync(NetworkStream stream)
    {
        StringBuilder command = new();
        byte[] next = new byte[1];
        while (true)
        {
            await stream.ReadExactlyAsync(next);
            if (next[0] == 0)
                return command.ToString();

            command.Append((char)next[0]);
        }
    }

    /// <summary>What it says of <paramref name="content" />; null to hang up instead.</summary>
    private async Task<string?> ReplyToAsync(NetworkStream stream, string content)
    {
        Streams++;
        _received.TrySetResult();
        if (IsStuck || content.Contains(HANGING))
            return await LeaveUnansweredAsync(stream);

        if (Held is { } held)
            await held.Task;

        if (ErrorsLeft > 0)
        {
            ErrorsLeft--;
            return ERROR;
        }

        if (content.Contains(KILLING))
        {
            _isRestarting = true;
            return null;
        }

        return content.Contains(INFECTED) ? "stream: Eicar-Signature FOUND"
            : content.Contains(OVER_SCAN_LIMIT) ? "stream: Heuristics.Limits.Exceeded.MaxFileSize FOUND"
            : content.Contains(FAILING) ? ERROR
            : content.Contains(CRASHING) ? null
            : content.Contains(GARBLED) ? "HTTP/1.1 400 Bad Request"
            : "stream: OK";
    }

    /// <summary>Says nothing until the client hangs up.</summary>
    private async Task<string?> LeaveUnansweredAsync(NetworkStream stream)
    {
        Unanswered++;
        await stream.CopyToAsync(Stream.Null);
        return null;
    }

    /// <summary>The streamed content; null once it is over <see cref="STREAM_LIMIT" /> or <see cref="FreeSpace" />, with the rest left unread.</summary>
    private async Task<byte[]?> ReadContentAsync(NetworkStream stream)
    {
        using MemoryStream content = new();
        byte[] length = new byte[sizeof(int)];
        while (content.Length <= Math.Min(STREAM_LIMIT, FreeSpace))
        {
            await stream.ReadExactlyAsync(length);
            byte[] chunk = new byte[BinaryPrimitives.ReadInt32BigEndian(length)];
            if (chunk.Length == 0)
                return content.ToArray();

            await stream.ReadExactlyAsync(chunk);
            content.Write(chunk);
        }

        return null;
    }
}
