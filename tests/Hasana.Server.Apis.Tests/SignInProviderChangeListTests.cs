using System.Net;
using Hasana.Application.Settings;
using Hasana.Application.SignIn;
using Hasana.Domain.Organisations;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the change list says of the sign-in provider and password sign-in.</summary>
public sealed class SignInProviderChangeListTests(PostgresContainer postgres)
{
    private const string NEW_SECRET = "a-rotated-client-secret";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Connecting_changing_and_switching_are_listed_with_who_and_when_and_never_the_secret()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        ISignInProviderService provider = server.Api<ISignInProviderService>(admin);
        await SignInProviderTests.ConnectAsync(server, admin);
        await provider.ConnectAsync(SignInProviderTests.Form(form => form.AllowedDomains = "alnoor.example"), Ct);
        await provider.ConnectAsync(SignInProviderTests.Form(form => (form.AllowedDomains, form.ClientSecret) = ("alnoor.example", NEW_SECRET)), Ct);
        await SignInProviderTests.ConnectAsync(server, admin);
        await SignInProviderTests.TurnPasswordSignInOffAsync(server, admin);
        await provider.SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = false }, Ct);
        await provider.SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = true }, Ct);

        IReadOnlyList<SettingChange> changes = (await server.Api<IOrganisationSettingsService>(admin).GetChangesAsync(Ct)).Reverse().ToList();

        string[] both = [FakeSignInProvider.ISSUER, FakeSignInProvider.CLIENT_ID, "alnoor.example", "alnoor.sa"];
        string[] one = [FakeSignInProvider.ISSUER, FakeSignInProvider.CLIENT_ID, "alnoor.example"];
        Assert.Equal(
            [OrganisationSetting.SignInProvider, OrganisationSetting.SignInProvider, OrganisationSetting.SignInProviderSecret, OrganisationSetting.SignInProvider, OrganisationSetting.PasswordSignIn, OrganisationSetting.PasswordSignIn],
            changes.Select(change => change.Setting));
        Assert.Equal([[], both, ["Set"], one, ["True"], ["False"]], changes.Select(change => change.From));
        Assert.Equal([both, one, ["Replaced"], both, ["False"], ["True"]], changes.Select(change => change.To));
        Assert.All(changes, change => Assert.Equal(("Huda Al-Harbi", server.Clock.GetUtcNow()), (change.ChangedBy, change.ChangedAt)));
        Assert.DoesNotContain(changes.SelectMany(change => change.From.Concat(change.To)), value => value.Contains(NEW_SECRET, StringComparison.Ordinal) || value.Contains(FakeSignInProvider.CLIENT_SECRET, StringComparison.Ordinal));
    }
}
