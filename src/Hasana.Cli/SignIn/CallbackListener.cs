using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Hasana.Cli.SignIn;

/// <summary>Waits on this computer for the browser to come back with the answer to a sign-in, and ignores any request without its state.</summary>
internal sealed class CallbackListener : IDisposable
{
    private const string PATH = "/callback";
    private const string PAGE = """
                                <!doctype html><html lang="en"><meta charset="utf-8"><title>Hasana CLI</title>
                                <body style="font-family:system-ui;text-align:center;margin-top:20vh">
                                <p>You can close this page and go back to the terminal.</p>
                                <p lang="ar" dir="rtl">يمكنك إغلاق هذه الصفحة والعودة إلى الطرفية.</p>
                                """;

    private readonly string _state;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _closing = new();
    private readonly TaskCompletionSource<Dictionary<string, string>> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The address the browser comes back to.</summary>
    public string Address { get; }

    /// <summary>The query the browser came back with.</summary>
    public Task<Dictionary<string, string>> Answer => _answer.Task;

    public CallbackListener(string state)
    {
        _state = state;
        _listener.Start();
        Address = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}{PATH}";
        _ = AcceptAsync();
    }

    /// <summary>Takes <paramref name="address" /> as the one the browser was sent back to; false when it is not.</summary>
    public bool TryAnswer(string address)
    {
        if (QueryOf(address) is not { } query)
            return false;

        _answer.TrySetResult(query);
        return true;
    }

    public void Dispose()
    {
        _closing.Cancel();
        _listener.Dispose();
        _closing.Dispose();
    }

    private async Task AcceptAsync()
    {
        CancellationToken closing = _closing.Token;
        try
        {
            while (true)
                _ = ServeAsync(await _listener.AcceptTcpClientAsync(closing), closing);
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            _answer.TrySetCanceled(CancellationToken.None);
        }
    }

    private async Task ServeAsync(TcpClient browser, CancellationToken closing)
    {
        using TcpClient connection = browser;
        try
        {
            await using NetworkStream stream = connection.GetStream();
            using StreamReader reader = new(stream, Encoding.ASCII);
            string[] request = (await reader.ReadLineAsync(closing) ?? string.Empty).Split(' ');
            while (await reader.ReadLineAsync(closing) is { Length: > 0 })
            {
            }

            string address = request is ["GET", { } target, _] ? $"http://127.0.0.1{target}" : string.Empty;
            bool isAnswer = QueryOf(address) is not null;
            byte[] page = isAnswer ? Encoding.UTF8.GetBytes(PAGE) : [];
            string head = $"HTTP/1.1 {(isAnswer ? "200 OK" : "404 Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {page.Length}\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), closing);
            await stream.WriteAsync(page, closing);
            TryAnswer(address);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
        }
    }

    /// <summary>The query of <paramref name="address" /> when it is this sign-in's answer; null otherwise.</summary>
    private Dictionary<string, string>? QueryOf(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) || uri.AbsolutePath != PATH)
            return null;

        Dictionary<string, string> query = [];
        foreach (string field in uri.Query.TrimStart('?').Split('&'))
        {
            string[] parts = field.Split('=', 2);
            query[parts[0]] = parts.Length == 2 ? Uri.UnescapeDataString(parts[1].Replace('+', ' ')) : string.Empty;
        }

        return query.GetValueOrDefault("state") == _state ? query : null;
    }
}
