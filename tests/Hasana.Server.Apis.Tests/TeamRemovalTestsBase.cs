using Hasana.Application.Goals;
using Hasana.Application.Settings;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Goals;
using Hasana.Domain.Organisations;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>Tests that each start with a team Film, which Huda leads and Omar and Rana work in, beside the teams of <see cref="ArtTeamCast" />.</summary>
public abstract class TeamRemovalTestsBase(PostgresContainer postgres) : RuleTestsBase(postgres)
{
    private protected FormCast Forms => new(Cast);

    private protected TaskTemplateCast Templates => new(Cast);

    private protected TestWorkspace Workspace => Cast.Workspace;

    private protected ITeamRemovalService Removals => RemovalsOf(Workspace.Admin);

    private protected ITeamRemovalService RemovalsOf(TestWorkspace.Member member) => Api<ITeamRemovalService>(member);

    private protected T Api<T>(TestWorkspace.Member member) where T : class => Workspace.Server.Api<T>(member.Browser);

    /// <summary>Makes the team, with whoever leads it and someone who works in it.</summary>
    private protected async Task<FilmTeam> AddFilmAsync(long? parentId = null)
    {
        long id = await Workspace.CreateTeamAsync("Film", parentId);
        return new FilmTeam(id, await Workspace.AddPersonToAsync("Huda Karim", (id, TeamRole.Lead)), await Workspace.AddPersonToAsync("Rana Aziz", (id, TeamRole.Member)));
    }

    private protected static NewGoalForm GoalOf(string name, long? teamId) =>
        new() { Name = name, TeamId = teamId, Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1) };

    /// <summary>What refuses the team's removal, by kind with how many there are and the names told.</summary>
    private protected static async Task<IReadOnlyList<(TeamHindranceKind Kind, int Count, string Names)>> HindrancesAsync(Refusal expected, Func<Task> call)
    {
        TeamRemovalRefusedException refused = await Assert.ThrowsAsync<TeamRemovalRefusedException>(call);
        Assert.Equal(expected, refused.Reason);
        return Told(refused.Refusal.Hindrances);
    }

    private protected static IReadOnlyList<(TeamHindranceKind Kind, int Count, string Names)> Told(IReadOnlyList<TeamHindrance> hindrances) =>
        hindrances.Select(hindrance => (hindrance.Kind, hindrance.Count, string.Join(", ", hindrance.Named.Select(item => item.Name)))).ToList();

    private protected static Task CloseAsync(TestWorkspace.Member member, long taskId) => SetStatusAsync(member, (taskId, WorkStatus.Done));

    private protected static Task SetStatusAsync(TestWorkspace.Member member, (long TaskId, WorkStatus Status) change) =>
        member.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = change.TaskId, Status = change.Status }, Ct);

    /// <summary>Has the member complete the project with a Complete update, or reopen it with another one.</summary>
    private protected Task CompleteAsync(TestWorkspace.Member member, (long ProjectId, bool IsCompleted) change) =>
        Api<IStatusUpdateService>(member).PostAsync(new NewStatusUpdateForm { ProjectId = change.ProjectId, Value = change.IsCompleted ? StatusUpdateValue.Complete : StatusUpdateValue.OnTrack, Title = "Week one" }, Ct);

    /// <summary>What the change list says of teams, newest first.</summary>
    private protected async Task<IReadOnlyList<(string From, string To)>> ChangeListAsync() =>
        (await Api<IOrganisationSettingsService>(Workspace.Admin).GetChangesAsync(Ct)).Where(change => change.Setting == OrganisationSetting.TeamStanding)
        .Select(change => (string.Join(' ', change.From), string.Join(' ', change.To))).ToList();

    /// <summary>The team Film, its lead and someone who works in it.</summary>
    private protected sealed record FilmTeam(long Id, TestWorkspace.Member Huda, TestWorkspace.Member Rana);
}
