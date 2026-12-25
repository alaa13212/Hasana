using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;

namespace Hasana.Server.Apis.Tests;

/// <summary>Cloudflare Turnstile answering Hasana's HTTP calls in-process, in the shapes of its siteverify address.</summary>
internal sealed class FakeTurnstile : HttpMessageHandler
{
    public const string SITE_KEY = "0x4AAAAAAA-site";
    public const string SECRET = "0x4AAAAAAA-secret";

    /// <summary>How long the test servers wait for an answer.</summary>
    public static readonly TimeSpan ANSWER_TIMEOUT = TimeSpan.FromSeconds(1);

    private readonly ConcurrentQueue<JsonObject> _asked = new();
    private readonly ConcurrentDictionary<string, bool> _passes = new();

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

    /// <summary>What the check gives the browser of a visitor who passes it, good for one sending.</summary>
    public string GivePass()
    {
        string pass = $"a-pass-{Guid.NewGuid()}";
        _passes[pass] = true;
        return pass;
    }

    public void Reset()
    {
        _passes.Clear();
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

        string token = asked["response"]!.GetValue<string>();
        if (_passes.TryUpdate(token, newValue: false, comparisonValue: true))
            return Answer(HttpStatusCode.OK);

        return Answer(HttpStatusCode.OK, _passes.ContainsKey(token) ? "timeout-or-duplicate" : "invalid-input-response");
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, params string[] errors) => new(status)
    {
        Content = JsonContent.Create(new JsonObject { ["success"] = errors.Length == 0, ["error-codes"] = new JsonArray(errors.Select(error => (JsonNode)error).ToArray()) }),
    };
}
