using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>What answers at the address of the web app's own interface, and at the one kept free for a public API.</summary>
public sealed class AppAddressTests(PostgresContainer postgres)
{
    private const string PAGE_TYPE = "text/html";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/api/v1")]
    [InlineData("/api/v1/")]
    [InlineData("/api/v1/SignInService/GetState")]
    [InlineData("/api/v1/attachments/1")]
    [InlineData("/api/v1/openapi.json")]
    public async Task Nothing_is_found_at_the_address_of_a_public_API(string address)
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
        using HttpClient visitor = workspace.Server.CreateDefaultClient();
        using HttpClient signedIn = workspace.Server.CreateDefaultClient(new CookieContainerHandler(workspace.Admin.Browser));
        using HttpClient bearer = workspace.Server.CreateDefaultClient();
        bearer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", agent.AccessToken);

        foreach (HttpClient caller in new[] { visitor, signedIn, bearer })
        {
            foreach (string method in new[] { "GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS" })
            {
                using HttpRequestMessage request = new(new HttpMethod(method), address);
                request.Headers.Accept.ParseAdd(PAGE_TYPE);
                using HttpResponseMessage answer = await caller.SendAsync(request, Ct);

                Assert.True(answer.StatusCode == HttpStatusCode.NotFound, $"{method} {address} answered {answer.StatusCode}.");
                Assert.Empty(await answer.Content.ReadAsByteArrayAsync(Ct));
            }
        }
    }

    [Theory]
    [InlineData("GET", "/api/app/NoService/Nothing", HttpStatusCode.OK)]
    [InlineData("GET", "/api/v10", HttpStatusCode.OK)]
    [InlineData("POST", "/api/app/NoService/Nothing", HttpStatusCode.MethodNotAllowed)]
    public async Task An_unknown_address_of_the_app_answers_as_any_other(string method, string address, HttpStatusCode status)
    {
        await using HasanaSession server = postgres.SharedSession();
        using HttpClient visitor = server.CreateDefaultClient();
        using HttpRequestMessage request = new(new HttpMethod(method), address);

        using HttpResponseMessage answer = await visitor.SendAsync(request, Ct);

        Assert.Equal(status, answer.StatusCode);
        Assert.Equal(status == HttpStatusCode.OK ? PAGE_TYPE : null, answer.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task The_app_calls_its_server_under_api_app()
    {
        await using HasanaSession server = postgres.SharedSession();
        using HttpClient visitor = server.CreateDefaultClient();
        using StringContent nothing = new("[]", Encoding.UTF8, "application/json");

        using HttpResponseMessage answer = await visitor.PostAsync("/api/app/SignInService/GetState", nothing, Ct);

        Assert.Equal((HttpStatusCode.OK, "application/json"), (answer.StatusCode, answer.Content.Headers.ContentType?.MediaType));
    }
}
