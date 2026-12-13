using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using static Hasana.Server.Apis.Tests.AgentClientCalls;
using static Hasana.Server.Apis.Tests.TestWorkspace;

namespace Hasana.Server.Apis.Tests;

/// <summary>Clients identified by the address of a metadata document, which Hasana fetches from an address a stranger chose.</summary>
public sealed class AgentClientDocumentTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_client_named_by_its_document_connects_and_the_consent_page_shows_its_host()
    {
        (string host, string document, string callback) = UniqueClient();
        using AgentClientDocuments hosts = new();
        hosts.Answer = () => Json(Document(new ClientDocument(document, callback)));
        await using TestWorkspace workspace = await StartAsync(postgres);
        using IDisposable route = workspace.Server.Documents.Register(host, hosts);
        Attempt attempt = NewAttempt(document, callback);

        ConsentView view = await workspace.Server.Agents.Consent(workspace.Admin.Browser).DescribeAsync(attempt.Query, Ct);
        Connected agent = await workspace.Server.Agents.ConnectClientAsync(workspace.Admin.Browser, attempt);

        Assert.Equal(("Desk helper", host, callback, false), (view.ClientName, view.ClientHost, view.ReturnAddress, view.IsReturnToThisComputer));
        Assert.Equal(HttpStatusCode.OK, await workspace.Server.Agents.CallMcpAsync(agent.AccessToken));
        Assert.Equal(new Uri(document), Assert.Single(hosts.Requests));
    }

    [Fact]
    public async Task Blocking_a_client_blocks_every_other_document_of_its_website()
    {
        (string host, string document, string callback) = UniqueClient();
        string name = $"Desk helper {postgres.NextUniqueId()}";
        using AgentClientDocuments hosts = new();
        hosts.Answer = () => Json(Document(new ClientDocument(document, callback) { Name = name }));
        await using TestWorkspace workspace = await StartAsync(postgres);
        using IDisposable route = workspace.Server.Documents.Register(host, hosts);
        Member user = await workspace.AddPersonAsync("Desk User");
        await workspace.Server.Agents.ConnectClientAsync(user.Browser, NewAttempt(document, callback));
        IAgentConnectionService connections = workspace.Server.Api<IAgentConnectionService>(workspace.Admin.Browser);
        long clientId = Assert.Single((await workspace.Server.Api<IAgentConnectionService>(user.Browser).GetOwnAsync(Ct)).Connections).ClientId;
        await connections.BlockClientAsync(clientId, Ct);
        string other = document + "x";
        hosts.Answer = () => Json(Document(new ClientDocument(other, callback) { Name = $"Another {postgres.NextUniqueId()}" }));

        await AssertRefusedAsync(Refusal.BlockedAgentClient, () => workspace.Server.Agents.Consent(user.Browser).DescribeAsync(NewAttempt(other, callback).Query, Ct));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("172.20.0.1")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fd00::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("64:ff9b::7f00:1")]
    public async Task A_document_on_a_host_that_is_not_public_is_never_asked_for(string address)
    {
        (string host, string document, string callback) = UniqueClient();
        using AgentClientDocuments hosts = new();
        hosts.Answer = () => Json(Document(new ClientDocument(document, callback)));
        hosts.Address = IPAddress.Parse(address);
        await using TestWorkspace workspace = await StartAsync(postgres);
        using IDisposable route = workspace.Server.Documents.Register(host, hosts);

        await AssertUnreadableAsync(workspace, (document, callback));

        Assert.Empty(hosts.Requests);
    }

    [Theory]
    [InlineData("https://127.0.0.1/client.json")]
    [InlineData("https://[::1]/client.json")]
    [InlineData("https://desk.example")]
    [InlineData("https://desk.example/client.json#part")]
    [InlineData("https://user@desk.example/client.json")]
    [InlineData("https://desk.example/a/../client.json")]
    public async Task An_address_that_cannot_name_a_document_is_never_asked_for(string clientId)
    {
        (string host, string document, string callback) = UniqueClient();
        using AgentClientDocuments hosts = new();
        hosts.Answer = () => Json(Document(new ClientDocument(document, callback)));
        await using TestWorkspace workspace = await StartAsync(postgres);
        using IDisposable route = workspace.Server.Documents.Register(host, hosts);

        await AssertUnreadableAsync(workspace, (clientId, callback));

        Assert.Empty(hosts.Requests);
    }

    [Theory]
    [InlineData("redirect")]
    [InlineData("missing")]
    [InlineData("too large")]
    [InlineData("not JSON")]
    [InlineData("another client id")]
    [InlineData("no name")]
    [InlineData("no usable address")]
    [InlineData("wants a secret")]
    public async Task A_document_that_cannot_be_relied_on_is_refused(string fault)
    {
        (string host, string document, string callback) = UniqueClient();
        using AgentClientDocuments hosts = new();
        hosts.Answer = () => fault switch
        {
            "redirect" => new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri($"https://{host}/other.json") } },
            "missing" => new HttpResponseMessage(HttpStatusCode.NotFound),
            "too large" => Json(Document(new ClientDocument(document, callback) { Name = new string('a', 20_000) })),
            "not JSON" => Json("<html></html>"),
            "another client id" => Json(Document(new ClientDocument("https://other.example/client.json", callback))),
            "no name" => Json(Document(new ClientDocument(document, callback) { Name = " " })),
            "no usable address" => Json(Document(new ClientDocument(document, $"http://{host}/callback"))),
            _ => Json(Document(new ClientDocument(document, callback) { Authentication = "client_secret_post" })),
        };
        await using TestWorkspace workspace = await StartAsync(postgres);
        using IDisposable route = workspace.Server.Documents.Register(host, hosts);

        await AssertUnreadableAsync(workspace, (document, callback));

        Assert.Single(hosts.Requests);
    }

    [Fact]
    public async Task A_document_is_read_again_after_an_hour()
    {
        (string host, string document, string callback) = UniqueClient();
        using AgentClientDocuments hosts = new();
        hosts.Answer = () => Json(Document(new ClientDocument(document, callback)));
        await using TestWorkspace workspace = await StartAsync(postgres);
        using IDisposable route = workspace.Server.Documents.Register(host, hosts);
        IAgentConsentService consent = workspace.Server.Agents.Consent(workspace.Admin.Browser);
        AuthorizationQuery query = NewAttempt(document, callback).Query;
        await consent.DescribeAsync(query, Ct);
        hosts.Answer = () => Json(Document(new ClientDocument(document, callback) { Name = "Desk helper 2" }));

        ConsentView soon = await consent.DescribeAsync(query, Ct);
        workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        ConsentView later = await consent.DescribeAsync(query, Ct);

        Assert.Equal(("Desk helper", "Desk helper 2"), (soon.ClientName, later.ClientName));
        Assert.Equal(2, hosts.Requests.Count);
    }

    [Fact]
    public async Task A_name_that_resolves_elsewhere_by_the_time_of_connecting_is_not_connected_to()
    {
        using TcpListener inside = new(IPAddress.Loopback, 0);
        inside.Start();
        int port = ((IPEndPoint)inside.LocalEndpoint).Port;
        using AgentClientDocuments hosts = new();
        hosts.ResolveInTurn(AgentClientDocuments.PUBLIC_ADDRESS, IPAddress.Loopback);
        await using TestWorkspace workspace = await StartAsync(postgres, builder =>
        {
            HasanaServer.WebOnly(builder);
            hosts.ResolveOnly(builder);
        });

        await AssertUnreadableAsync(workspace, ($"https://rebinding.example:{port}/client.json", "https://rebinding.example/callback"));

        Assert.False(inside.Pending());
    }

    private (string Host, string Document, string Callback) UniqueClient()
    {
        string host = $"desk-{postgres.NextUniqueId()}.example";
        return (host, $"https://{host}/oauth/client.json", $"https://{host}/callback");
    }

    private static Task AssertUnreadableAsync(TestWorkspace workspace, (string ClientId, string Callback) target) =>
        AssertRefusedAsync(Refusal.UnreadableClientMetadata,
            () => workspace.Server.Agents.Consent(workspace.Admin.Browser).DescribeAsync(NewAttempt(target.ClientId, target.Callback).Query, Ct));

    private static string Document(ClientDocument document) => JsonSerializer.Serialize(new
    {
        client_id = document.ClientId,
        client_name = document.Name,
        redirect_uris = new[] { document.Callback },
        token_endpoint_auth_method = document.Authentication,
    });

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed record ClientDocument(string ClientId, string Callback)
    {
        public string Name { get; init; } = "Desk helper";
        public string Authentication { get; init; } = "none";
    }
}
