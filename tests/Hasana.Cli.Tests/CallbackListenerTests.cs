using System.Net;
using System.Net.Sockets;
using Hasana.Cli.SignIn;

namespace Hasana.Cli.Tests;

/// <summary>What the CLI takes as the browser's answer to a sign-in.</summary>
public sealed class CallbackListenerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_a_request_with_the_state_of_the_sign_in_answers_it()
    {
        using CallbackListener listener = new("mine");
        using HttpClient browser = new();
        using TcpClient idle = new();
        await idle.ConnectAsync(IPAddress.Loopback, new Uri(listener.Address).Port, Ct);

        HttpResponseMessage foreign = await browser.GetAsync($"{listener.Address}?code=a&state=other", Ct);
        HttpResponseMessage elsewhere = await browser.GetAsync(new Uri(new Uri(listener.Address), "/favicon.ico?state=mine"), Ct);
        bool isAnsweredEarly = listener.Answer.IsCompleted;
        HttpResponseMessage own = await browser.GetAsync($"{listener.Address}?code=a%2Bb&state=mine", Ct);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.OK), (foreign.StatusCode, elsewhere.StatusCode, own.StatusCode));
        Assert.False(isAnsweredEarly);
        Assert.Equal("a+b", (await listener.Answer.WaitAsync(TimeSpan.FromSeconds(10), Ct))["code"]);
    }

    [Fact]
    public async Task An_address_the_person_pastes_answers_it_too()
    {
        using CallbackListener listener = new("mine");

        Assert.False(listener.TryAnswer("what?"));
        Assert.True(listener.TryAnswer("http://127.0.0.1:1/callback?error=access_denied&state=mine"));
        Assert.Equal("access_denied", (await listener.Answer)["error"]);
    }
}
