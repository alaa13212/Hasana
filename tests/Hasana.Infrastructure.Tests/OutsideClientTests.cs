using System.Net;
using System.Net.Sockets;
using System.Text;
using Hasana.Infrastructure.DependencyInjection;
using Hasana.Infrastructure.GitHub;
using Hasana.Infrastructure.Import;
using Hasana.Infrastructure.SignIn;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.Tests;

/// <summary>The HTTP clients for hosts outside Hasana, as registered, against a server on this computer.</summary>
public sealed class OutsideClientTests : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly ServiceProvider _services = BuildServices();
    private readonly TcpListener _inside = new(IPAddress.Loopback, 0);

    private string Address => $"http://127.0.0.1:{((IPEndPoint)_inside.LocalEndpoint).Port}/";

    public OutsideClientTests() => _inside.Start();

    public async ValueTask DisposeAsync()
    {
        _inside.Dispose();
        await _services.DisposeAsync();
    }

    [Theory]
    [InlineData(ProviderClient.HTTP_CLIENT_NAME)]
    [InlineData(GitHubClient.HTTP_CLIENT_NAME)]
    [InlineData(AsanaClient.HTTP_CLIENT_NAME)]
    public async Task An_internal_address_is_called_and_its_redirect_is_not_followed(string client)
    {
        Task redirecting = RedirectOnceAsync();

        using HttpResponseMessage answer = await ClientOf(client).GetAsync(Address, Ct);
        await redirecting;

        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.False(_inside.Pending());
    }

    [Theory]
    [InlineData(AsanaClient.FILE_HTTP_CLIENT_NAME)]
    [InlineData(KeepProviderPictureHandler.HTTP_CLIENT_NAME)]
    public async Task A_client_for_downloads_does_not_connect_to_an_internal_address(string client)
    {
        await Assert.ThrowsAsync<HttpRequestException>(() => ClientOf(client).GetAsync(Address, Ct));

        Assert.False(_inside.Pending());
    }

    private HttpClient ClientOf(string name) => _services.GetRequiredService<IHttpClientFactory>().CreateClient(name);

    /// <summary>Answers one request with a redirect to the same server.</summary>
    private async Task RedirectOnceAsync()
    {
        using TcpClient caller = await _inside.AcceptTcpClientAsync(Ct);
        await using NetworkStream stream = caller.GetStream();
        using StreamReader request = new(stream);
        while (await request.ReadLineAsync(Ct) is { Length: > 0 })
        {
        }

        await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 302 Found\r\nLocation: {Address}next\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), Ct);
    }

    private static ServiceProvider BuildServices()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Hasana"] = "Host=localhost" }).Build();
        return new ServiceCollection().AddLogging().AddSingleton(configuration).AddInfrastructure(configuration, shouldRunJobs: false).BuildServiceProvider();
    }
}
