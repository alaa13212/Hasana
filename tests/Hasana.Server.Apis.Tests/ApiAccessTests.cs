using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class ApiAccessTests(PostgresContainer postgres)
{
    /// <summary>The only calls anyone may make without a session: what a fresh install and signing in need.</summary>
    private static readonly string[] OPEN_TO_ANYONE =
    [
        "AboutService/GetAbout",
        "InviteService/Accept",
        "InviteService/Open",
        "PasswordResetService/Request",
        "PasswordResetService/Reset",
        "SetupService/SetUp",
        "SignInService/FinishProviderSignIn",
        "SignInService/GetState",
        "SignInService/SignIn",
        "SignInService/SignInWithAdminSignInLink",
        "SignInService/SignOut",
        "SignInService/StartProviderSignIn",
    ];

    [Fact]
    public async Task Every_API_call_needs_a_session_unless_it_is_open_to_anyone_on_purpose()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        server.CreateClient();

        RouteEndpoint[] calls = server.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText!.StartsWith($"/{RemoteRoutes.PREFIX}/", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(calls);
        Assert.Equal(OPEN_TO_ANYONE, calls.Where(IsOpenToAnyone).Select(Route).Order());
        Assert.All(calls.Where(call => !IsOpenToAnyone(call)), call => Assert.NotEmpty(call.Metadata.GetOrderedMetadata<IAuthorizeData>()));
    }

    private static bool IsOpenToAnyone(RouteEndpoint call) => call.Metadata.GetMetadata<IAllowAnonymous>() is not null;

    private static string Route(RouteEndpoint call) => call.RoutePattern.RawText![(RemoteRoutes.PREFIX.Length + 2)..];
}
