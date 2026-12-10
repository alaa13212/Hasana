using System.Net;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class SessionEndedHandlerTests : BunitContext
{
    [Fact]
    public async Task A_call_answered_with_401_sends_the_member_straight_to_sign_in_with_a_full_reload()
    {
        HttpClient http = HttpAnsweringWith(HttpStatusCode.Unauthorized);

        HttpResponseMessage response = await http.GetAsync("/api/v1/anything", Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        Assert.EndsWith(SignInPage.ROUTE, navigation.Uri);
        Assert.True(navigation.History.First().Options.ForceLoad);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Any_other_answer_leaves_the_member_where_they_are(HttpStatusCode status)
    {
        HttpClient http = HttpAnsweringWith(status);

        await http.GetAsync("/api/v1/anything", Xunit.TestContext.Current.CancellationToken);

        Assert.DoesNotContain(SignInPage.ROUTE, Services.GetRequiredService<NavigationManager>().Uri);
    }

    private HttpClient HttpAnsweringWith(HttpStatusCode status) =>
        new(new SessionEndedHandler(Services.GetRequiredService<NavigationManager>()) { InnerHandler = new Answer(status) })
        {
            BaseAddress = new Uri("http://localhost/"),
        };

    /// <summary>A server that answers every call with one status.</summary>
    private sealed class Answer(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status));
    }
}
