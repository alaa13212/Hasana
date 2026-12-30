using System.Net;
using System.Text;
using System.Text.Json;

namespace Hasana.RemoteService.Tests;

/// <summary>What a caller gets for each text the server may send.</summary>
public sealed class RemoteAnswerTests
{
    private const string ROUTE = "Calculator/Add";
    private const string SUM = """{ "value": 5, "expression": "٢ + 3" }""";

    /// <summary>A text too long to be read in one piece.</summary>
    private static readonly string LONG = new('a', 100_000);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_answer_comes_with_the_text_it_was_sent_as()
    {
        RemoteAnswer<Sum> answer = await AskAsync<Sum>($$"""{"status":"Ok","result":{{SUM}}}""");

        Assert.Equal(new Sum(5, "٢ + 3"), answer.Value);
        Assert.Equal(SUM, Encoding.UTF8.GetString(answer.Json!.Value.Span));
    }

    [Theory]
    [InlineData("[1,2]")]
    [InlineData("[]")]
    public async Task A_list_comes_with_its_text(string sent)
    {
        RemoteAnswer<IReadOnlyList<int>> answer = await AskAsync<IReadOnlyList<int>>($$"""{"status":"Ok","result":{{sent}}}""");

        Assert.Equal(sent, $"[{string.Join(',', answer.Value)}]");
        Assert.Equal(sent, Encoding.UTF8.GetString(answer.Json!.Value.Span));
    }

    [Fact]
    public async Task A_single_value_and_plain_JSON_are_read_too()
    {
        Assert.Equal(7, (await AskAsync<int>("""{"status":"Ok","result":7}""")).Value);
        Assert.Equal(SUM, (await AskAsync<JsonElement>($$"""{"status":"Ok","result":{{SUM}}}""")).Value.GetRawText());
    }

    [Theory]
    [InlineData("""{"result":{"value":5,"expression":""},"status":"Ok"}""")]
    [InlineData("""{"Status":"ok","Result":{"value":5,"expression":""}}""")]
    [InlineData("""{"status":"Ok","result":{"value":5,"expression":""},"message":"Later"}""")]
    public async Task An_envelope_written_another_way_is_read_as_well(string envelope) => Assert.Equal(5, (await AskAsync<Sum>(envelope)).Value.Value);

    [Fact]
    public async Task An_answer_in_another_encoding_is_read_as_well()
    {
        RemoteAnswer<Sum> answer = await AskAsync<Sum>($$"""{"status":"Ok","result":{{SUM}}}""", new Sending(HttpStatusCode.OK, Encoding.Unicode));

        Assert.Equal("٢ + 3", answer.Value.Expression);
        Assert.Null(answer.Json);
    }

    [Theory]
    [InlineData("""{"status":"Ok"}""")]
    [InlineData("""{"status":"Ok","result":null}""")]
    [InlineData("""{"status":"Ok","result":{"value":5""")]
    [InlineData("""{"status":"Ok","result":{"value":5}}}""")]
    [InlineData("null")]
    [InlineData("")]
    public async Task A_success_without_a_whole_result_fails(string envelope) => await Assert.ThrowsAsync<RemoteServiceException>(() => AskAsync<Sum>(envelope));

    [Theory]
    [InlineData("""{"status":"Ok","result":[]}""")]
    [InlineData("""{"status":"Ok","result":{"value":"many"}}""")]
    public async Task A_result_of_another_form_fails_as_JSON(string envelope) => await Assert.ThrowsAsync<JsonException>(() => AskAsync<Sum>(envelope));

    [Fact]
    public async Task A_refusal_and_a_fault_reach_a_caller_who_wants_a_result()
    {
        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            AskAsync<Sum>("""{"status":"Error","error":{"type":"refused","data":"Not your team"}}""", new Sending(HttpStatusCode.BadRequest, Encoding.UTF8)));
        RemoteServiceException fault = await Assert.ThrowsAsync<RemoteServiceException>(() =>
            AskAsync<Sum>("""{"status":"Fault","message":"Broken","correlationId":"c1"}""", new Sending(HttpStatusCode.InternalServerError, Encoding.UTF8)));

        Assert.Equal("Not your team", refusal.Message);
        Assert.Equal(("Broken", "c1", 500), (fault.Message, fault.CorrelationId, fault.StatusCode));
    }

    /// <summary>What a proxy, or a server that is starting, answers in Hasana's place.</summary>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "", "Your session has ended. Sign in again.")]
    [InlineData(HttpStatusCode.Forbidden, "<html>Forbidden</html>", "You don't have permission to do this.")]
    [InlineData(HttpStatusCode.BadGateway, "<html>Bad gateway</html>", "Remote call 'Calculator/Add' returned HTTP 502 without an envelope.")]
    [InlineData(HttpStatusCode.OK, "<html>Sign in to this network</html>", "Remote call 'Calculator/Add' returned HTTP 200 without an envelope.")]
    public async Task An_answer_that_is_not_from_Hasana_fails_with_its_status(HttpStatusCode status, string sent, string message)
    {
        RemoteServiceException failure = await Assert.ThrowsAsync<RemoteServiceException>(() => AskAsync<Sum>(sent, new Sending(status, Encoding.UTF8)));

        Assert.Equal((message, (int)status), (failure.Message, failure.StatusCode));
    }

    [Fact]
    public async Task A_very_large_answer_is_read_whole()
    {
        string sent = $"[{string.Join(',', Enumerable.Repeat(SUM, 200_000))}]";

        RemoteAnswer<IReadOnlyList<Sum>> answer = await AskAsync<IReadOnlyList<Sum>>($$"""{"status":"Ok","result":{{sent}}}""");

        Assert.Equal(200_000, answer.Value.Count);
        Assert.All(answer.Value, sum => Assert.Equal(new Sum(5, "٢ + 3"), sum));
        Assert.Equal(Encoding.UTF8.GetByteCount(sent), answer.Json!.Value.Length);
    }

    [Fact]
    public async Task A_very_large_answer_is_read_with_pauses()
    {
        NotingContext context = new();
        SynchronizationContext? before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        Task<RemoteAnswer<string[]>?> reading = RemoteAnswerReader.ReadAsync<string[]>(Encoding.UTF8.GetBytes($$"""{"status":"Ok","result":["{{LONG}}","{{LONG}}"]}"""), Ct);
        SynchronizationContext.SetSynchronizationContext(before);

        Assert.Equal([LONG, LONG], (await reading)!.Value.Value);
        Assert.True(context.HasPaused);
    }

    [Fact]
    public async Task Reading_a_very_large_answer_ends_once_it_is_cancelled()
    {
        using CancellationTokenSource leaving = new();
        NotingContext context = new() { OnPaused = leaving.Cancel };
        SynchronizationContext? before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        Task<RemoteAnswer<string[]>?> reading = RemoteAnswerReader.ReadAsync<string[]>(Encoding.UTF8.GetBytes($$"""{"status":"Ok","result":["{{LONG}}","{{LONG}}"]}"""), leaving.Token);
        SynchronizationContext.SetSynchronizationContext(before);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
    }

    [Theory]
    [InlineData("""{"result":""", ""","status":"Ok"}""")]
    [InlineData("""{"status":"Ok","result":""", ""","message":"Later"}""")]
    public async Task A_very_large_envelope_written_another_way_is_read_as_well(string before, string after) =>
        Assert.Equal(100_000, (await AskAsync<string>($"{before}\"{LONG}\"{after}")).Value.Length);

    [Theory]
    [InlineData("")]
    [InlineData("}}")]
    public async Task A_very_large_success_without_a_whole_result_fails(string end) =>
        await Assert.ThrowsAsync<RemoteServiceException>(() => AskAsync<string>($$"""{"status":"Ok","result":"{{LONG}}"{{end}}"""));

    [Fact]
    public async Task A_very_large_refusal_reaches_a_caller_who_wants_a_result()
    {
        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            AskAsync<Sum>($$$"""{"status":"Error","error":{"type":"refused","data":"{{{LONG}}}"}}""", new Sending(HttpStatusCode.BadRequest, Encoding.UTF8)));

        Assert.Equal(LONG, refusal.Message);
    }

    /// <summary>What a call returns when the server sends <paramref name="envelope" />.</summary>
    private static async Task<RemoteAnswer<TResult>> AskAsync<TResult>(string envelope, Sending? sending = null)
    {
        using HttpClient http = new(new FixedServer(envelope, sending ?? new Sending(HttpStatusCode.OK, Encoding.UTF8)));
        http.BaseAddress = new Uri("https://hasana.example/");
        return await new RemoteServiceInvoker(http, [new RefusedExceptionConverter()]).AskAsync<TResult>(ROUTE, [], Ct);
    }

    /// <summary>Answers every request with <paramref name="envelope" />.</summary>
    private sealed class FixedServer(string envelope, Sending sending) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(sending.Status) { Content = new StringContent(envelope, sending.Encoding, "application/json") });
    }

    /// <summary>Notes whether what runs in it lets something else run.</summary>
    private sealed class NotingContext : SynchronizationContext
    {
        public bool HasPaused { get; private set; }

        /// <summary>Runs at each pause; null for nothing.</summary>
        public Action? OnPaused { get; init; }

        public override void Post(SendOrPostCallback d, object? state)
        {
            HasPaused = true;
            OnPaused?.Invoke();
            base.Post(d, state);
        }
    }

    /// <summary>How an envelope is sent.</summary>
    private sealed record Sending(HttpStatusCode Status, Encoding Encoding);
}
