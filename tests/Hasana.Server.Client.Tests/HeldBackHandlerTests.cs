using System.Net;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class HeldBackHandlerTests : BunitContext
{
    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    [Fact]
    public async Task A_call_held_back_for_a_missing_code_opens_the_authenticator_code_page_to_come_back_afterwards()
    {
        Navigation.NavigateTo("/projects/1");

        await AskAsync(isHeldBack: true);

        NavigationHistory opened = Navigation.History.First();
        Assert.EndsWith("/authenticator-code?return-to=%2Fprojects%2F1", opened.Uri, StringComparison.Ordinal);
        Assert.True(opened.Options.ForceLoad);
    }

    [Fact]
    public async Task Another_call_that_is_not_allowed_leaves_the_person_where_they_are()
    {
        await AskAsync(isHeldBack: false);

        Assert.Empty(Navigation.History);
    }

    [Fact]
    public async Task A_call_held_back_on_the_authenticator_code_page_does_not_open_it_again()
    {
        Navigation.NavigateTo(AuthenticatorCodePage.ROUTE);

        await AskAsync(isHeldBack: true);

        Assert.Single(Navigation.History);
    }

    private async Task AskAsync(bool isHeldBack)
    {
        using HttpClient http = new(new HeldBackHandler(Navigation) { InnerHandler = new Answer(isHeldBack) });
        HttpResponseMessage response = await http.GetAsync("http://localhost/api/app/anything", Xunit.TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>A server that forbids every call, saying that it was held back for a missing code when it was.</summary>
    private sealed class Answer(bool isHeldBack) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpResponseMessage response = new(HttpStatusCode.Forbidden);
            if (isHeldBack)
                response.Headers.Add(IAuthenticatorCodeGate.HELD_BACK_HEADER, "1");

            return Task.FromResult(response);
        }
    }
}
