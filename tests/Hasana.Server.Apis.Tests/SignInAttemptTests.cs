using System.Net;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Invites;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.AuthenticatorCodes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.SignIn;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>How often a password may be tried at sign-in for one email.</summary>
public sealed class SignInAttemptTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string NEW_PASSWORD = "a brand new passphrase";
    private static readonly TimeSpan MOMENT = TimeSpan.FromSeconds(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _omar = $"omar.{postgres.NextUniqueId()}@alnoor.example";
    private readonly string _nobody = $"nobody.{postgres.NextUniqueId()}@alnoor.example";
    private readonly Outbox _outbox = new();
    private TestWorkspace _workspace = null!;

    private HasanaSession Server => _workspace.Server;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, HasanaServer.Email(_outbox));
        SentInvite sent = await Server.Api<IInviteService>(_workspace.Admin.Browser).InviteAsync(new InviteForm { Name = "Omar Haddad", Email = _omar }, Ct);
        await Server.Api<IInviteService>().AcceptAsync(InviteTests.Accept(sent.Token), Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task After_ten_wrong_passwords_each_further_one_waits_a_minute_whether_or_not_a_person_has_the_email(bool isOfPerson)
    {
        string email = isOfPerson ? _omar : _nobody;
        await FailAsync(email, 10);

        await AssertWaitsAsync(email);
        Server.Clock.Advance(TimeSpan.FromMinutes(1) - MOMENT);
        await AssertWaitsAsync(email);
        Server.Clock.Advance(MOMENT);
        await FailAsync(email, 1);
        await AssertWaitsAsync(email);
        Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await FailAsync(email, 1);
    }

    [Fact]
    public async Task The_right_password_waits_too_and_then_starts_the_count_again()
    {
        await FailAsync(_omar, 10);
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManySignInAttempts, () => TryAsync(_omar, InviteTests.INVITED_PASSWORD));

        Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await TryAsync(_omar, InviteTests.INVITED_PASSWORD);

        await FailAsync(_omar, 10);
        await AssertWaitsAsync(_omar);
    }

    [Fact]
    public async Task The_count_is_of_one_email_however_it_is_typed()
    {
        await FailAsync(_omar, 9);
        await FailAsync($"  {_omar.ToUpperInvariant()} ", 1);

        await AssertWaitsAsync(_omar);
        await FailAsync(_nobody, 1);
    }

    [Fact]
    public async Task Of_many_wrong_passwords_at_once_ten_are_checked_and_one_after_each_minute()
    {
        await AssertCheckedAtOnceAsync(10);
        Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await AssertCheckedAtOnceAsync(1);
    }

    [Fact]
    public async Task The_right_password_starts_the_count_again_before_the_authenticator_code_is_given()
    {
        CookieContainer browser = new();
        await Server.Api<ISignInService>(browser).SignInAsync(new PasswordSignIn { Email = _omar, Password = InviteTests.INVITED_PASSWORD }, Ct);
        IAuthenticatorCodeService codes = Server.Api<IAuthenticatorCodeService>(browser);
        AuthenticatorSecret secret = new((await codes.StartSetupAsync(Ct)).Secret);
        string code = secret.CodeAt(AuthenticatorSecret.StepAt(Server.Clock.GetUtcNow()));
        await codes.AddAsync(new AddAuthenticatorCodeForm { Secret = secret.Text, Password = InviteTests.INVITED_PASSWORD, Code = code }, Ct);
        await FailAsync(_omar, 9);

        await TestWorkspace.AssertRefusedAsync(Refusal.AuthenticatorCodeRequired, () => TryAsync(_omar, InviteTests.INVITED_PASSWORD));

        await FailAsync(_omar, 10);
    }

    [Fact]
    public async Task A_completed_password_reset_starts_the_count_again()
    {
        await FailAsync(_omar, 10);
        IPasswordResetService resets = Server.Api<IPasswordResetService>();
        await resets.RequestAsync(new PasswordResetRequest { Email = _omar }, Ct);
        await AssertWaitsAsync(_omar);

        await resets.ResetAsync(new PasswordResetForm { Token = _outbox.LastTokenTo(_omar), Password = NEW_PASSWORD }, Ct);

        await TryAsync(_omar, NEW_PASSWORD);
    }

    [Fact(DisableParallelization = true)]
    public async Task A_count_is_removed_an_hour_after_the_last_wrong_password()
    {
        await FailAsync(_nobody, 10);
        Server.Clock.Advance(TimeSpan.FromMinutes(30));
        await FailAsync(_omar, 9);
        Server.Clock.Advance(TimeSpan.FromMinutes(30) + MOMENT);

        await Server.RunCheckAsync<OldWrongPasswordWorker>();

        await FailAsync(_omar, 1);
        await AssertWaitsAsync(_omar);
        await FailAsync(_nobody, 10);
    }

    /// <summary>Of 25 wrong passwords for one email at once, <paramref name="expected" /> are checked and the others must wait.</summary>
    private async Task AssertCheckedAtOnceAsync(int expected)
    {
        Refusal?[] outcomes = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => TestWorkspace.OutcomeAsync(() => TryAsync(_omar, "not the password"))));

        Assert.Equal((expected, 25 - expected), (outcomes.Count(outcome => outcome == Refusal.WrongEmailOrPassword), outcomes.Count(outcome => outcome == Refusal.TooManySignInAttempts)));
    }

    private Task AssertWaitsAsync(string email) => TestWorkspace.AssertRefusedAsync(Refusal.TooManySignInAttempts, () => TryAsync(email, "not the password"));

    private async Task FailAsync(string email, int count)
    {
        for (int attempt = 0; attempt < count; attempt++)
            await TestWorkspace.AssertRefusedAsync(Refusal.WrongEmailOrPassword, () => TryAsync(email, "not the password"));
    }

    private Task TryAsync(string email, string password) =>
        Server.Api<ISignInService>(new CookieContainer()).SignInAsync(new PasswordSignIn { Email = email, Password = password }, Ct);
}
