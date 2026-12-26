using System.Text.Json;
using Bunit;
using Hasana.Application.Branding;
using Hasana.Application.SignIn;
using Hasana.RemoteService;
using Hasana.Server.Client.DependencyInjection;
using Hasana.Server.Client.Reading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using TestContext = Xunit.TestContext;

namespace Hasana.Server.Client.Tests;

/// <summary>What the page asked for while the app was starting, taken by the app's own first calls.</summary>
public sealed class FirstReadsTests : BunitContext
{
    private const string EARLY = "Early";
    private const string TAKE = "take";

    private static readonly string BRANDING = RemoteRoutes.RouteOf(nameof(IOrganisationBrandingService), nameof(IOrganisationBrandingService.GetAsync));
    private static readonly string STATE = RemoteRoutes.RouteOf(nameof(ISignInService), nameof(ISignInService.GetStateAsync));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeRemoteServer _server = new();
    private readonly EarlyAnswers _early;

    public FirstReadsTests()
    {
        _early = new EarlyAnswers(_server, new FakeTimeProvider());
        DefaultServerAnswers.Configure(_server);
        Services.AddServerClient();
        Services.AddScoped(_ => _early);
    }

    [Fact]
    public async Task The_first_call_of_each_takes_what_the_page_was_answered_with_its_text()
    {
        BunitJSModuleInterop module = JSInterop.SetupModule("./js/firstReads.js");
        module.Setup<byte[]?>(TAKE, BRANDING).SetResult(EnvelopeOf(OrganisationBranding.NONE with { Name = EARLY }));
        module.Setup<byte[]?>(TAKE, STATE).SetResult(EnvelopeOf(new SignInState(true, DefaultServerAnswers.ADMIN, true)));
        Services.GetRequiredService<IFirstReads>().Offer();

        RemoteAnswer<OrganisationBranding> branding = await _early.AskAsync<OrganisationBranding>(BRANDING, [], Ct);
        await _early.AskAsync<SignInState>(STATE, [], Ct);

        Assert.Equal(EARLY, branding.Value.Name);
        Assert.NotNull(branding.Json);
        Assert.Empty(_server.Routes);

        await _early.AskAsync<SignInState>(STATE, [], Ct);
        Assert.Equal([STATE], _server.Routes);
    }

    [Fact]
    public async Task The_app_asks_for_itself_when_the_page_has_no_answer()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.GetRequiredService<IFirstReads>().Offer();

        await _early.AskAsync<SignInState>(STATE, [], Ct);

        Assert.Equal([STATE], _server.Routes);
    }

    /// <summary>What Hasana sends for <paramref name="result" />.</summary>
    private static byte[] EnvelopeOf<TResult>(TResult result) =>
        JsonSerializer.SerializeToUtf8Bytes(new RemoteEnvelope { Status = RemoteStatus.Ok, Result = RemoteJson.ToElement(result) }, RemoteJson.OPTIONS);
}
