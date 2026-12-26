using System.Net;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Projects;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class UnenvelopedFailureTests(PostgresContainer postgres)
{
    private const string CAUSE = "The gate broke";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_call_that_fails_before_its_service_runs_names_the_cause()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres, BreakGate);
        HasanaSession other = workspace.AddServer(BreakGate);

        await AssertNamesCauseAsync(workspace.Admin.Projects);
        await AssertNamesCauseAsync(other.Api<IProjectService>(workspace.Admin.Browser));
    }

    private static void BreakGate(IWebHostBuilder builder)
    {
        HasanaServer.WebOnly(builder);
        builder.ConfigureTestServices(services => services.AddScoped<IAuthenticatorCodeGate, BrokenGate>());
    }

    private static async Task AssertNamesCauseAsync(IProjectService projects)
    {
        RemoteServiceException failure = await Assert.ThrowsAsync<RemoteServiceException>(() => projects.GetProjectsAsync(Ct));

        Assert.Equal((int)HttpStatusCode.InternalServerError, failure.StatusCode);
        Assert.Contains("ProjectService/GetProjects", failure.Message);
        Assert.Contains(CAUSE, failure.ToString());
        Assert.Contains(nameof(BrokenGate), failure.ToString());
    }

    private sealed class BrokenGate : IAuthenticatorCodeGate
    {
        public Task<bool> MustAddAsync(CancellationToken cancellationToken) => throw new InvalidOperationException(CAUSE);
    }
}
