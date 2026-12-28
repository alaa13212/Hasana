using System.Collections.Concurrent;
using System.Net;

namespace Hasana.Server.Apis.Tests;

/// <summary>The hosts outside Hasana that the pictures of sign-in accounts lie on.</summary>
internal sealed class FakePictureHost : HttpMessageHandler
{
    /// <summary>What each address answers; any other answers 404.</summary>
    public ConcurrentDictionary<string, Func<CancellationToken, Task<HttpResponseMessage>>> Answers { get; } = new();

    /// <summary>The addresses asked for, in order.</summary>
    public ConcurrentQueue<string> Asked { get; } = new();

    /// <summary>Has <paramref name="address" /> answer <paramref name="file" />.</summary>
    public void Put(string address, byte[] file) => Answers[address] = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(file) });

    /// <summary>Has <paramref name="address" /> redirect to <paramref name="next" />.</summary>
    public void Move(string address, string next) => Answers[address] = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri(next) } });

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string address = request.RequestUri!.AbsoluteUri;
        Asked.Enqueue(address);
        return Answers.TryGetValue(address, out Func<CancellationToken, Task<HttpResponseMessage>>? answer) ? answer(cancellationToken) : Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
