using System.Security.Cryptography;
using System.Text;
using Hasana.Application.GitHub;
using Hasana.Server.Apis.Extensions;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the address GitHub delivers webhooks to reads, and how much of it at a time.</summary>
public sealed class GitHubWebhookTests(PostgresContainer postgres) : IAsyncLifetime
{
    /// <summary>A well-formed signature of nothing the app signed.</summary>
    private const string FORGED = "sha256=0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    /// <summary>How long a test lets the server take before it counts as not answering.</summary>
    private static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(20);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;

    public async ValueTask InitializeAsync() => _workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebAndWorkers);

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Without_a_connected_app_a_delivery_is_turned_away_before_its_body_is_read()
    {
        HeldBody body = new();

        Assert.Equal(StatusCodes.Status401Unauthorized, await SendAsync(new Delivery(body, FORGED)).WaitAsync(PATIENCE, Ct));
        Assert.False(body.Asked.IsCompleted);
    }

    [Theory]
    [InlineData("")]
    [InlineData("sha256=")]
    [InlineData("sha256=0123")]
    [InlineData("sha1=000123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    [InlineData("sha256=0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdeg")]
    [InlineData("sha256=0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef00")]
    public async Task A_delivery_without_a_well_formed_signature_is_turned_away_before_its_body_is_read(string signature)
    {
        await ConnectAsync();
        HeldBody body = new();

        Assert.Equal(StatusCodes.Status401Unauthorized, await SendAsync(new Delivery(body, signature)).WaitAsync(PATIENCE, Ct));
        Assert.False(body.Asked.IsCompleted);
    }

    [Fact]
    public async Task A_delivery_larger_than_GitHub_sends_is_refused_and_the_largest_is_taken()
    {
        await ConnectAsync();
        byte[] largest = new byte[GitHubEndpointExtensions.MAX_DELIVERY_BYTES];
        byte[] larger = new byte[GitHubEndpointExtensions.MAX_DELIVERY_BYTES + 1];
        HeldBody unread = new();

        Assert.Equal(StatusCodes.Status202Accepted, await SendAsync(new Delivery(new MemoryStream(largest), Sign(largest), largest.Length)));
        Assert.Equal(StatusCodes.Status202Accepted, await SendAsync(new Delivery(new MemoryStream(largest), Sign(largest))));
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, await SendAsync(new Delivery(new MemoryStream(larger), Sign(larger))));
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, await SendAsync(new Delivery(unread, FORGED, larger.Length)).WaitAsync(PATIENCE, Ct));
        Assert.False(unread.Asked.IsCompleted);
    }

    [Fact]
    public async Task A_delivery_waits_for_a_place_and_is_taken_when_one_comes_free()
    {
        await ConnectAsync();
        (HeldBody[] bodies, Task<int>[] held) = await FillPlacesAsync();
        HeldBody next = new();

        Task<int> waiting = SendAsync(new Delivery(next, Sign([])));
        await Task.Delay(TimeSpan.FromMilliseconds(300), TimeProvider.System, Ct);
        Assert.False(next.Asked.IsCompleted);
        bodies[0].End();
        await next.Asked.WaitAsync(PATIENCE, Ct);
        next.End();

        Assert.Equal(StatusCodes.Status202Accepted, await waiting.WaitAsync(PATIENCE, Ct));
        foreach (HeldBody body in bodies)
            body.End();

        Assert.All(await Task.WhenAll(held).WaitAsync(PATIENCE, Ct), status => Assert.Equal(StatusCodes.Status401Unauthorized, status));
    }

    [Fact]
    public async Task A_delivery_no_place_comes_free_for_fails_unread()
    {
        await ConnectAsync();
        (HeldBody[] bodies, Task<int>[] held) = await FillPlacesAsync();
        HeldBody next = new();

        Task<int> waiting = SendAsync(new Delivery(next, Sign([])));
        TimeSpan passed = TimeSpan.Zero;
        while (!waiting.IsCompleted && passed + GitHubEndpointExtensions.WAIT_LIMIT < GitHubEndpointExtensions.READ_LIMIT)
        {
            await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromSeconds(1), TimeProvider.System, Ct));
            _workspace.Server.Clock.Advance(GitHubEndpointExtensions.WAIT_LIMIT);
            passed += GitHubEndpointExtensions.WAIT_LIMIT;
        }

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, await waiting.WaitAsync(PATIENCE, Ct));
        Assert.False(next.Asked.IsCompleted);
        foreach (HeldBody body in bodies)
            body.End();

        await Task.WhenAll(held).WaitAsync(PATIENCE, Ct);
    }

    [Fact]
    public async Task Senders_that_never_finish_lose_their_places()
    {
        await ConnectAsync();
        (_, Task<int>[] held) = await FillPlacesAsync();

        _workspace.Server.Clock.Advance(GitHubEndpointExtensions.READ_LIMIT);

        Assert.All(await Task.WhenAll(held).WaitAsync(PATIENCE, Ct), status => Assert.Equal(StatusCodes.Status408RequestTimeout, status));
        Assert.Equal(StatusCodes.Status202Accepted, await SendAsync(new Delivery(new MemoryStream(), Sign([]))).WaitAsync(PATIENCE, Ct));
    }

    private static string Sign(byte[] body) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(FakeGitHub.WEBHOOK_SECRET), body));

    private Task<GitHubSettings> ConnectAsync() => _workspace.Server.Api<IGitHubService>(_workspace.Admin.Browser).SaveKeysAsync(GitHubTests.Keys(), Ct);

    /// <summary>Has senders that send nothing hold every place in memory.</summary>
    private async Task<(HeldBody[] Bodies, Task<int>[] Held)> FillPlacesAsync()
    {
        HeldBody[] bodies = Enumerable.Range(0, GitHubEndpointExtensions.MAX_DELIVERIES).Select(_ => new HeldBody()).ToArray();
        Task<int>[] held = bodies.Select(body => SendAsync(new Delivery(body, FORGED))).ToArray();
        await Task.WhenAll(bodies.Select(body => body.Asked)).WaitAsync(PATIENCE, Ct);
        return (bodies, held);
    }

    /// <summary>Delivers GitHub's <c>ping</c> as <paramref name="delivery" />; the status it is answered with.</summary>
    private async Task<int> SendAsync(Delivery delivery)
    {
        TestServer server = (TestServer)_workspace.Server.Services.GetRequiredService<IServer>();
        HttpContext answered = await server.SendAsync(http =>
        {
            http.Request.Method = HttpMethods.Post;
            http.Request.Path = GitHubRoutes.WEBHOOKS;
            http.Request.Headers["X-GitHub-Event"] = "ping";
            http.Request.Headers["X-Hub-Signature-256"] = delivery.Signature;
            http.Request.ContentLength = delivery.Length;
            http.Request.Body = delivery.Body;
        }, Ct);
        return answered.Response.StatusCode;
    }

    /// <summary>A delivery's body and signature header, and the length it announces, or null to announce none.</summary>
    private readonly record struct Delivery(Stream Body, string Signature, long? Length = null);
}
