using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What opens while nobody can tell who is signed in.</summary>
public sealed class SignInGateTests : LocalisedContextBase
{
    private const string CONTENT = "content";
    private const string NOTICE = "#no-connection";

    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    public SignInGateTests() => Services.AddSingleton<TimeProvider>(_clock);

    [Theory]
    [InlineData("en", "No connection. Hasana opens as soon as there is one.")]
    [InlineData("ar", "لا يوجد اتصال. سيُفتح Hasana فور عودة الاتصال.")]
    public void Opening_without_a_connection_says_so_and_goes_on_by_itself_once_there_is_one(string code, string words)
    {
        UseLanguage(code);
        Lose();
        IRenderedComponent<SignInGate> gate = Render<SignInGate>(parameters => parameters.Add(shown => shown.Route, Home.ROUTE).Add(shown => shown.ChildContent, _ => CONTENT));
        Assert.Equal(words, gate.Find(NOTICE).TextContent.Trim());
        AssertFitsAPhone(gate);

        _clock.Advance(SignInStateBase.ASK_EVERY);
        Assert.Single(gate.FindAll(NOTICE));
        Return(DefaultServerAnswers.ADMIN);
        _clock.Advance(SignInStateBase.ASK_EVERY);

        gate.WaitForAssertion(() => Assert.Equal(CONTENT, gate.Markup.Trim()));
    }

    [Fact]
    public void A_person_who_is_not_signed_in_is_sent_to_sign_in_once_there_is_a_connection()
    {
        Lose();
        IRenderedComponent<SignInGate> gate = Render<SignInGate>(parameters => parameters.Add(shown => shown.Route, Home.ROUTE).Add(shown => shown.ChildContent, _ => CONTENT));

        Return(null);
        _clock.Advance(SignInStateBase.ASK_EVERY);

        gate.WaitForAssertion(() => Assert.EndsWith(SignInPage.ROUTE, Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal));
    }

    [Fact]
    public void Setting_a_password_without_a_connection_says_so_and_goes_on_by_itself()
    {
        Lose();
        IRenderedComponent<PasswordSignInGate> gate = Render<PasswordSignInGate>(parameters => parameters.Add(shown => shown.ChildContent, _ => CONTENT));
        Assert.Single(gate.FindAll(NOTICE));

        Return(null);
        _clock.Advance(SignInStateBase.ASK_EVERY);

        gate.WaitForAssertion(() => Assert.Equal(CONTENT, gate.Markup.Trim()));
    }

    private void Lose() => Server.Refuse<ISignInService, SignInState>(service => service.GetStateAsync(default), Refusal.NoConnection);

    private void Return(SignedInPerson? person) => Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, person, true));
}
