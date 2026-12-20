using Hasana.Application.Localisation;
using Hasana.Application.Projects;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class PersonLanguageTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _huda = null!;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (art, TeamRole.Member));
        _project = await _huda.CreateProjectAsync("Spring release", art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(31)]
    [InlineData(24 * 60)]
    public async Task Switching_language_on_a_signed_in_page_keeps_the_session_for_the_reload(int minutesSinceSignIn)
    {
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(minutesSinceSignIn));

        foreach (Language language in new[] { Language.ARABIC, Language.ENGLISH })
        {
            await _workspace.Server.Api<IPersonLanguageService>(_huda.Browser).SaveAsync(language, Ct);

            SignInState reloaded = await _workspace.Server.Api<ISignInService>(_huda.Browser).GetStateAsync(Ct);
            IReadOnlyList<ProjectSummary> projects = await _huda.Projects.GetActiveProjectsAsync(Ct);
            Assert.Equal(_huda.Id, reloaded.Person?.Id);
            Assert.Contains(projects, project => project.Id == _project);
        }
    }
}
