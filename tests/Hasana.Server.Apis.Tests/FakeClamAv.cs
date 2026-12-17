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

    /// <summary>Content over the fake's stream size limit.</summary>
    public const string OVERSIZE = "OVERSIZE";

    /// <summary>Content over a scan limit of a daemon that reports those.</summary>
    public const string OVER_SCAN_LIMIT = "DEEP";

    private const string COMMAND = "zINSTREAM\0";

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    /// <summary>Whether it hangs up without an answer, as an unreachable daemon.</summary>
    public bool IsDown { get; set; }

    public string Address => $"127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

    public FakeClamAv()
    {
        _listener.Start();
        _ = AcceptAsync();
    }

    public void Dispose() => _listener.Stop();

    private async Task AcceptAsync()
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync();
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

            NetworkStream stream = client.GetStream();
            await stream.ReadExactlyAsync(new byte[COMMAND.Length]);
            string content = Encoding.UTF8.GetString(await ReadContentAsync(stream));
            string reply = content.Contains(INFECTED) ? "stream: Eicar-Signature FOUND"
                : content.Contains(OVERSIZE) ? "INSTREAM size limit exceeded. ERROR"
                : content.Contains(OVER_SCAN_LIMIT) ? "stream: Heuristics.Limits.Exceeded.MaxFileSize FOUND"
                : "stream: OK";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(reply + "\0"));
        }
    }

    private static async Task<byte[]> ReadContentAsync(NetworkStream stream)
    {
        using MemoryStream content = new();
        byte[] length = new byte[sizeof(int)];
        while (true)
        {
            await stream.ReadExactlyAsync(length);
            byte[] chunk = new byte[BinaryPrimitives.ReadInt32BigEndian(length)];
            if (chunk.Length == 0)
                return content.ToArray();

            await stream.ReadExactlyAsync(chunk);
            content.Write(chunk);
        }
    }
}
