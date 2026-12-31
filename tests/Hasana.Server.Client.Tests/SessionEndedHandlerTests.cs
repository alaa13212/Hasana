using System.Net;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class SessionEndedHandlerTests : BunitContext
{
    private readonly StubBrowserCopies _browser = new();
    private readonly SigningOut _signingOut = new();
    private int _clearCount;
    private bool _isLeftBeforeCleared;

    [Fact]
    public async Task A_call_answered_with_401_sends_the_member_straight_to_sign_in_with_a_full_reload()
    {
        HttpClient http = HttpAnsweringWith(HttpStatusCode.Unauthorized);

        HttpResponseMessage response = await http.GetAsync("/api/app/anything", Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        Assert.EndsWith(SignInPage.ROUTE, navigation.Uri);
        Assert.True(navigation.History.First().Options.ForceLoad);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, 1)]
    [InlineData(HttpStatusCode.Unauthorized, 0)]
    public async Task The_copies_go_once_the_session_has_ended(HttpStatusCode status, int count)
    {
        await _browser.MarkAsync(IBrowserCopies.OWNER, "1");

        await HttpAnsweringWith(status).GetAsync("/api/app/anything", Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(count, _browser.Texts.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Any_other_answer_leaves_the_member_where_they_are(HttpStatusCode status)
    {
        HttpClient http = HttpAnsweringWith(status);

        await http.GetAsync("/api/app/anything", Xunit.TestContext.Current.CancellationToken);

        Assert.DoesNotContain(SignInPage.ROUTE, Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, true, 1)]
    [InlineData(HttpStatusCode.Unauthorized, true, 1)]
    [InlineData(HttpStatusCode.Unauthorized, false, 0)]
    public async Task Every_text_of_the_person_goes_before_the_page_does_only_when_the_account_is_deactivated(HttpStatusCode status, bool isDeactivated, int count)
    {
        await HttpAnsweringWith(status, isDeactivated).GetAsync("/api/app/anything", Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(count, _clearCount);
        Assert.False(_isLeftBeforeCleared);
    }

    [Fact]
    public async Task A_session_that_ended_keeps_the_page_that_was_open_for_after_signing_in()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/projects/1?task=1");

        await HttpAnsweringWith(HttpStatusCode.Unauthorized).GetAsync("/api/app/anything", Xunit.TestContext.Current.CancellationToken);

        Assert.EndsWith("/sign-in?return-to=%2Fprojects%2F1%3Ftask%3D1", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_session_the_person_is_ending_leaves_where_they_go_to_the_sign_out()
    {
        _signingOut.Begin();

        await HttpAnsweringWith(HttpStatusCode.Unauthorized).GetAsync("/api/app/anything", Xunit.TestContext.Current.CancellationToken);

        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
    }

    private HttpClient HttpAnsweringWith(HttpStatusCode status, bool isDeactivated = false) =>
        new(new SessionEndedHandler(Services.GetRequiredService<NavigationManager>(), new DeviceCopies(_browser, TimeProvider.System), _signingOut, ClearAsync) { InnerHandler = new Answer(status, isDeactivated) })
        {
            BaseAddress = new Uri("http://localhost/"),
        };

    private Task ClearAsync()
    {
        _clearCount++;
        _isLeftBeforeCleared = Services.GetRequiredService<BunitNavigationManager>().History.Count > 0;
        return Task.CompletedTask;
    }

    /// <summary>A server that answers every call with one status, and says that the account is deactivated when it is.</summary>
    private sealed class Answer(HttpStatusCode status, bool isDeactivated) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpResponseMessage response = new(status);
            if (isDeactivated)
                response.Headers.Add(SessionRecheck.DEACTIVATED_HEADER, "1");

            return Task.FromResult(response);
        }
    }
}
