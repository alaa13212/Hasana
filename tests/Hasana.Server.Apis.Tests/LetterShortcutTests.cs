using Hasana.Application.Shortcuts;
using Hasana.Application.SignIn;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class LetterShortcutTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Haddad", (art, TeamRole.Member));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Letter_shortcuts_start_on_and_the_switch_is_kept_on_the_persons_own_account()
    {
        Assert.True(await HasLetterShortcutsAsync(_huda));

        await _workspace.Server.Api<ILetterShortcutService>(_huda.Browser).SaveAsync(false, Ct);

        Assert.False(await HasLetterShortcutsAsync(_huda));
        Assert.True(await HasLetterShortcutsAsync(_omar));

        await _workspace.Server.Api<ILetterShortcutService>(_huda.Browser).SaveAsync(true, Ct);

        Assert.True(await HasLetterShortcutsAsync(_huda));
    }

    private async Task<bool?> HasLetterShortcutsAsync(TestWorkspace.Member member) =>
        (await _workspace.Server.Api<ISignInService>(member.Browser).GetStateAsync(Ct)).Person?.HasLetterShortcuts;
}
