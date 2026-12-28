using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>How often a request reads the caller's standing and the team tree, and what has them read again: Lina leads Art below Studio, where Dina is a member.</summary>
public sealed class SharedRightsTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly QueryCount _queries = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _dina = null!;
    private long _studio;
    private long _art;

    public async ValueTask InitializeAsync()
    {
        _workspace = await _queries.StartAloneAsync(postgres);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", _studio);
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _dina = await _workspace.AddPersonToAsync("Dina Sabbagh", (_art, TeamRole.Member));
    }

    public ValueTask DisposeAsync() => _workspace.DisposeAsync();

    [Theory]
    [InlineData("AssignTask", false)]
    [InlineData("Relate", false)]
    [InlineData("ChangeDates", false)]
    [InlineData("GetForm", true)]
    [InlineData("GetOverview", true)]
    [InlineData("GetTask", true)]
    public async Task A_request_reads_no_standing_and_no_team_tree_twice_between_two_locks(string name, bool isRead)
    {
        long project = await _lina.CreateProjectAsync("Spring release", _art);
        long task = await _lina.QuickAddAsync(project, "Sketch");
        long other = await _lina.QuickAddAsync(project, "Ink");
        IFormService forms = _workspace.Server.Api<IFormService>(_lina.Browser);
        long form = await forms.CreateFormAsync(new NewFormForm { ProjectId = project, Name = "Banner request" }, Ct);
        Func<Task> call = name switch
        {
            "AssignTask" => () => _lina.AssignAsync(task, _dina.Id),
            "Relate" => () => _workspace.Server.Api<IRelatedTaskService>(_lina.Browser).RelateAsync(new RelateTaskForm { TaskId = task, RelatedId = other }, Ct),
            "ChangeDates" => () => _lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, new DateOnly(2030, 1, 1)), Ct),
            "GetForm" => () => forms.GetFormAsync(form, Ct),
            "GetOverview" => () => _workspace.Server.Api<IProjectOverviewService>(_lina.Browser).GetOverviewAsync(project, Ct),
            _ => () => _lina.Tasks.GetTaskAsync(task, Ct),
        };

        IReadOnlyList<int> reads = await _queries.RightsReadsAsync(call, isRead);

        Assert.NotEmpty(reads);
        Assert.All(reads, times => Assert.Equal(1, times));
    }

    [Fact]
    public async Task A_change_shares_rights_from_its_first_lock_and_reads_them_again_after_each_further_one() =>
        await InScopeAsync(async (db, _) =>
        {
            await db.ChangeTogetherAsync(async () =>
            {
                Assert.True(await LeadsArtAsync(db));
                await SeatLinaElsewhereAsync(TeamRole.Member);
                Assert.False(await LeadsArtAsync(db));

                await db.HoldDependenciesAsync(Ct);
                Assert.False(await LeadsArtAsync(db));
                await SeatLinaElsewhereAsync(TeamRole.Lead);
                Assert.False(await LeadsArtAsync(db));

                await db.HoldPersonSharedAsync(_lina.Id, Ct);
                Assert.True(await LeadsArtAsync(db));
            });

            await SeatLinaElsewhereAsync(TeamRole.Member);
            Assert.False(await LeadsArtAsync(db));
        });

    [Fact]
    public async Task Steps_that_share_in_a_change_read_rights_again_after_a_lock_unless_it_holds_every_row_as_firmly_already() =>
        await InScopeAsync(async (db, reads) => await db.ChangeHoldingAsync($"SELECT 1 FROM teams WHERE id = {_art} FOR KEY SHARE", () => reads.ShareAsync(async () =>
        {
            Assert.False(await IsReadAgainAfterAsync($"SELECT 1 FROM teams WHERE id = ANY({new[] { _art }}) ORDER BY id FOR KEY SHARE"));
            Assert.True(await IsReadAgainAfterAsync($"SELECT 1 FROM teams WHERE id = ANY({new[] { _art, _studio }}) ORDER BY id FOR KEY SHARE"));
            Assert.True(await IsReadAgainAfterAsync($"SELECT 1 FROM teams WHERE id = {_art} FOR NO KEY UPDATE"));
            Assert.False(await IsReadAgainAfterAsync($"SELECT 1 FROM teams WHERE id = {_art} FOR SHARE"));
            Assert.True(await IsReadAgainAfterAsync($"SELECT 1 FROM projects WHERE id = {_art} FOR KEY SHARE"));
            Assert.True(await IsReadAgainAfterAsync($"SELECT 1 FROM teams WHERE id = {_art} FOR SHARE; SELECT 1 FROM people WHERE id = {_dina.Id} FOR SHARE"));
            Assert.True(await IsReadAgainAfterAsync($"SELECT 1 FROM teams WHERE id = {_art} OR parent_id = {_art} FOR SHARE"));

            async Task<bool> IsReadAgainAfterAsync(FormattableString hold)
            {
                bool didLead = await LeadsArtAsync(db);
                await SeatLinaElsewhereAsync(didLead ? TeamRole.Member : TeamRole.Lead);
                await db.Database.ExecuteSqlAsync(hold, Ct);
                bool isReadAgain = await LeadsArtAsync(db) != didLead;
                await SeatLinaElsewhereAsync(didLead ? TeamRole.Lead : TeamRole.Member);
                await db.HoldDependenciesAsync(Ct);
                return isReadAgain;
            }
        })));

    [Fact]
    public async Task A_change_that_was_not_asked_to_share_reads_rights_again_after_locking_a_row_it_holds() =>
        await InScopeAsync(async (db, _) => await db.ChangeHoldingTeamAsync(_art, async () =>
        {
            Assert.True(await LeadsArtAsync(db));
            await SeatLinaElsewhereAsync(TeamRole.Member);
            await db.ChangeHoldingTeamAsync(_art, async () => Assert.False(await LeadsArtAsync(db)));
        }));

    [Fact]
    public async Task A_change_within_a_read_that_shares_reads_rights_again_after_its_lock_and_once_it_is_over() =>
        await InScopeAsync(async (db, reads) => await reads.ShareAsync(async () =>
        {
            Assert.True(await LeadsArtAsync(db));
            await SeatLinaElsewhereAsync(TeamRole.Member);
            Assert.True(await LeadsArtAsync(db));

            await Assert.ThrowsAsync<InvalidOperationException>(() => db.ChangeHoldingTeamAsync(_art, async () =>
            {
                Assert.False(await LeadsArtAsync(db));
                await db.TeamMemberships.Where(membership => membership.PersonId == _lina.Id).ExecuteUpdateAsync(set => set.SetProperty(membership => membership.Role, TeamRole.Lead), Ct);
                Assert.True(await LeadsArtAsync(db));
                throw new InvalidOperationException("Undone.");
            }));

            Assert.False(await LeadsArtAsync(db));
        }));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_change_made_again_after_a_lost_race_reads_rights_again(bool isHolding) =>
        await InScopeAsync(async (db, reads) => await reads.ShareAsync(async () =>
        {
            List<bool> led = new();
            Func<Task> change = async () =>
            {
                led.Add(await LeadsArtAsync(db));
                if (led.Count > 1)
                    return;

                await SeatLinaElsewhereAsync(TeamRole.Member);
                throw new DbUpdateConcurrencyException();
            };

            await (isHolding ? db.ChangeHoldingAsync($"SELECT 1 FROM projects FOR UPDATE", change) : db.ChangeResolvingConflictsAsync(change));

            Assert.Equal([true, false], led);
        }));

    [Fact]
    public async Task A_change_reads_the_rights_it_wrote_itself() =>
        await InScopeAsync(async (db, _) => await db.ChangeHoldingTeamAsync(_art, async () =>
        {
            Assert.True(await LeadsArtAsync(db));

            TeamMembership seat = await db.TeamMemberships.SingleAsync(membership => membership.PersonId == _lina.Id, Ct);
            seat.Role = TeamRole.Member;
            await db.SaveChangesAsync(Ct);
            Assert.False(await LeadsArtAsync(db));

            db.TeamMemberships.Add(new TeamMembership { TeamId = _studio, PersonId = _lina.Id, Role = TeamRole.Lead });
            await db.SaveChangesAsync(Ct);
            Assert.True(await LeadsArtAsync(db));

            await db.Teams.Where(team => team.Id == _art).ExecuteUpdateAsync(set => set.SetProperty(team => team.ParentId, (long?)null), Ct);
            Assert.False(await LeadsArtAsync(db));

            Person lina = await db.People.SingleAsync(person => person.Id == _lina.Id, Ct);
            lina.IsWorkspaceAdmin = true;
            await db.SaveChangesAsync(Ct);
            Assert.True((await db.ReadStandingAsync(_lina.Id, Ct)).IsWorkspaceAdmin);

            lina.DeactivatedAt = HasanaServer.START;
            await db.SaveChangesAsync(Ct);
            Assert.False((await db.ReadStandingAsync(_lina.Id, Ct)).IsWorkspaceAdmin);

            await db.TeamMemberships.Where(membership => membership.PersonId == _lina.Id).ExecuteDeleteAsync(Ct);
            Assert.Empty((await db.ReadStandingAsync(_lina.Id, Ct)).Roles);
        }));

    /// <summary>Runs <paramref name="steps" /> with the context and the shared reads of one scope of the server.</summary>
    private async Task InScopeAsync(Func<HasanaDbContext, ISharedReads, Task> steps)
    {
        await using AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope();
        await steps(scope.ServiceProvider.GetRequiredService<HasanaDbContext>(), scope.ServiceProvider.GetRequiredService<ISharedReads>());
    }

    private async Task<bool> LeadsArtAsync(HasanaDbContext db) =>
        (await db.ReadTeamTreeAsync(Ct)).RightsIn(_art, await db.ReadStandingAsync(_lina.Id, Ct)).Has(TeamRight.Lead);

    /// <summary>Gives Lina <paramref name="role" /> in Art on another connection.</summary>
    private async Task SeatLinaElsewhereAsync(TeamRole role)
    {
        await using HasanaDbContext elsewhere = _workspace.OpenDatabase();
        await elsewhere.TeamMemberships.Where(membership => membership.PersonId == _lina.Id).ExecuteUpdateAsync(set => set.SetProperty(membership => membership.Role, role), Ct);
    }
}
