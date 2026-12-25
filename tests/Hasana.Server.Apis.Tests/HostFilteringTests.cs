using System.Net;
using Hasana.Infrastructure.Agents;

namespace Hasana.Server.Apis.Tests;

public sealed class HostFilteringTests(PostgresContainer postgres)
{
    private const string PUBLIC_URL = "https://hasana.alnoor.example:8443/";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(ConfiguredAddress.PUBLIC_URL_KEY)]
    [InlineData(ConfiguredAddress.EMAIL_PUBLIC_URL_KEY)]
    public async Task Once_an_address_is_set_only_it_and_the_loopback_names_are_answered(string setting)
    {
        await using TestWorkspace workspace = await StartAsync((setting, PUBLIC_URL));

        string[] answered = ["hasana.alnoor.example", "HASANA.alnoor.example:8443", "localhost", "localhost:8080", "127.0.0.1:8080", "[::1]:8080"];
        string[] refused = ["rebound.attacker.example:8080", "hasana:8080", "192.168.1.20:8080"];

        Assert.Equal(All(HttpStatusCode.OK, answered), await AskAsync(workspace, answered));
        Assert.Equal(All(HttpStatusCode.BadRequest, refused), await AskAsync(workspace, refused));
    }

    [Fact]
    public async Task An_address_of_its_own_for_emails_is_answered_too()
    {
        await using TestWorkspace workspace = await StartAsync((ConfiguredAddress.PUBLIC_URL_KEY, PUBLIC_URL), (ConfiguredAddress.EMAIL_PUBLIC_URL_KEY, "https://tasks.alnoor.example"));

        string[] answered = ["hasana.alnoor.example", "tasks.alnoor.example"];

        Assert.Equal(All(HttpStatusCode.OK, answered), await AskAsync(workspace, answered));
    }

    [Theory]
    [InlineData("https://xn--ogbhs0f.example", "xn--ogbhs0f.example")]
    [InlineData("https://حسنة.example", "xn--ogbhs0f.example")]
    [InlineData("http://[fd00::5]:8080", "[fd00::5]:8080")]
    public async Task An_address_of_any_form_answers_to_the_host_a_browser_names(string address, string host)
    {
        await using TestWorkspace workspace = await StartAsync((ConfiguredAddress.PUBLIC_URL_KEY, address));

        Assert.Equal(All(HttpStatusCode.OK, host), await AskAsync(workspace, host));
    }

    [Theory]
    [InlineData("localhost;hasana", HttpStatusCode.OK, HttpStatusCode.BadRequest)]
    [InlineData("*", HttpStatusCode.OK, HttpStatusCode.OK)]
    public async Task AllowedHosts_set_by_the_operator_takes_the_place_of_the_address(string allowed, HttpStatusCode named, HttpStatusCode other)
    {
        await using TestWorkspace workspace = await StartAsync((ConfiguredAddress.PUBLIC_URL_KEY, PUBLIC_URL), ("AllowedHosts", allowed));

        Assert.Equal([("hasana:8080", named), ("hasana.alnoor.example", other)], await AskAsync(workspace, "hasana:8080", "hasana.alnoor.example"));
    }

    [Fact]
    public async Task Without_an_address_set_every_host_is_answered()
    {
        await using TestWorkspace workspace = await StartAsync((ConfiguredAddress.PUBLIC_URL_KEY, string.Empty));

        string[] hosts = ["rebound.attacker.example", "192.168.1.20:8080"];

        Assert.Equal(All(HttpStatusCode.OK, hosts), await AskAsync(workspace, hosts));
    }

    [Theory]
    [InlineData("hasana.alnoor.example")]
    [InlineData("localhost:8080")]
    public async Task An_address_without_http_or_https_is_refused_by_name(string address)
    {
        Exception refusal = await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await using TestWorkspace workspace = await StartAsync((ConfiguredAddress.PUBLIC_URL_KEY, address));
        });

        Assert.Contains("Hasana__PublicUrl", refusal.ToString());
    }

    /// <summary>What the server answers to a request for the setup page that names each of <paramref name="hosts" />.</summary>
    private static async Task<IEnumerable<(string Host, HttpStatusCode Status)>> AskAsync(TestWorkspace workspace, params string[] hosts)
    {
        using HttpClient client = workspace.Server.CreateClient();
        List<(string, HttpStatusCode)> answers = new();
        foreach (string host in hosts)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, "/setup");
            request.Headers.Host = host;
            using HttpResponseMessage response = await client.SendAsync(request, Ct);
            answers.Add((host, response.StatusCode));
        }

        return answers;
    }

    private static IEnumerable<(string, HttpStatusCode)> All(HttpStatusCode status, params string[] hosts) => hosts.Select(host => (host, status));

    private Task<TestWorkspace> StartAsync(params (string Key, string Value)[] settings) => TestWorkspace.StartIsolatedAsync(postgres, builder =>
    {
        HasanaServer.WebOnly(builder);
        foreach ((string key, string value) in settings)
            builder.UseSetting(key, value);
    });
}
