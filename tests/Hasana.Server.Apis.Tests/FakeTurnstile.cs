using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;

namespace Hasana.Server.Apis.Tests;

/// <summary>Cloudflare Turnstile answering Hasana's HTTP calls in-process, in the shapes of its siteverify address.</summary>
internal sealed class FakeTurnstile : HttpMessageHandler
{
    public const string SITE_KEY = "0x4AAAAAAA-site";
    public const string SECRET = "0x4AAAAAAA-secret";

    /// <summary>What the check gives the browser of a visitor who passes it; it is good for any number of sendings here.</summary>
    public const string PASS = "a-pass";

    /// <summary>How long the test servers wait for an answer.</summary>
    public static readonly TimeSpan ANSWER_TIMEOUT = TimeSpan.FromSeconds(1);

    private readonly ConcurrentQueue<JsonObject> _asked = new();

    /// <summary>What Hasana asked, in order.</summary>
    public IReadOnlyList<JsonObject> Asked => _asked.ToList();

    /// <summary>Whether it refuses every secret.</summary>
    public bool ShouldRefuseKeys { get; set; }

    /// <summary>Whether it takes calls and never answers.</summary>
    public bool IsSilent { get; set; }

    /// <summary>Whether it answers every call with a server error that is no JSON.</summary>
    public bool IsDown { get; set; }

    /// <summary>What happens while Hasana waits for an answer; null for nothing.</summary>
    public Func<Task>? WhileAsked { get; set; }

    public void Reset()
    {
        _asked.Clear();
        ShouldRefuseKeys = false;
        IsSilent = false;
        IsDown = false;
        WhileAsked = null;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Assert.Equal("https://challenges.cloudflare.com/turnstile/v0/siteverify", request.RequestUri!.AbsoluteUri);
        JsonObject asked = (await request.Content!.ReadFromJsonAsync<JsonObject>(cancellationToken))!;
        _asked.Enqueue(asked);
        if (WhileAsked is { } happening)
            await happening();

        if (IsSilent)
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);

        if (IsDown)
            return new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("<html>Bad gateway</html>") };

        if (ShouldRefuseKeys || asked["secret"]!.GetValue<string>() != SECRET)
            return Answer(HttpStatusCode.BadRequest, "invalid-input-secret");

        return asked["response"]!.GetValue<string>() == PASS ? Answer(HttpStatusCode.OK) : Answer(HttpStatusCode.OK, "invalid-input-response");
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, params string[] errors) => new(status)
    {
        Content = JsonContent.Create(new JsonObject { ["success"] = errors.Length == 0, ["error-codes"] = new JsonArray(errors.Select(error => (JsonNode)error).ToArray()) }),
    };
}
