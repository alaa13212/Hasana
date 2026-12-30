using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>What becomes of a Required reviewer and a Follower in a Task template who can no longer read the project.</summary>
public sealed class StandingEntryTests(PostgresContainer postgres) : TaskTemplateTestsBase(postgres)
{
    private long _template;

    [Fact]
    public async Task Whoever_is_removed_as_a_Project_member_loses_both_places_and_the_Project_activity_records_it()
    {
        await AddMemberAsync(Cast.Omar);
        await NameAsync(Cast.Omar, Cast.Dina);

        await RemoveMemberAsync(Cast.Omar);

        await AssertNamedAsync(Cast.Dina);
        Assert.Equal(2, await RuleChangesAsync());
        TaskDetail made = await UseTemplateAsync();
        Assert.Equal([Cast.Dina.Id], made.Followers.Select(follower => follower.Id));
        await Mona.RequestApprovalAsync(made.Id, Sami);
        Assert.Equal(new[] { Cast.Dina.Id, Sami.Id }.Order(), (await Mona.Tasks.GetTaskAsync(made.Id, Ct)).Review!.Deliverables[0].Reviewers.Select(reviewer => reviewer.Person.Id).Order());
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Cast.Omar.Tasks.GetTaskAsync(made.Id, Ct));
    }

    [Fact]
    public async Task Whoever_still_reads_the_project_when_removed_as_a_member_keeps_both_places()
    {
        await AddMemberAsync(Cast.Dina);
        await NameAsync(Cast.Dina);

        await RemoveMemberAsync(Cast.Dina);

        await AssertNamedAsync(Cast.Dina);
        Assert.Equal(1, await RuleChangesAsync());
    }

    [Fact]
    public async Task A_project_that_turns_Private_drops_those_it_shuts_out()
    {
        await SetVisibilityAsync(ItemVisibility.Public);
        await NameAsync(Cast.Omar, Cast.Dina);

        await SetVisibilityAsync(ItemVisibility.Private);

        await AssertNamedAsync(Cast.Dina);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Leaving_the_team_or_becoming_its_Guest_drops_both_places(bool isMadeGuest)
    {
        await NameAsync(Cast.Dina, Sami);

        await (isMadeGuest
            ? Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.ArtId, PersonId = Cast.Dina.Id, Role = TeamRole.Guest }, Ct)
            : Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Dina.Id, Ct));

        await AssertNamedAsync(Sami);
        Assert.Equal(2, await RuleChangesAsync());
    }

    [Fact]
    public async Task A_team_that_moves_drops_those_who_read_its_projects_from_above()
    {
        await NameAsync(Cast.Lina, Cast.Dina);

        await Workspace.Admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = Cast.ArtId, ParentId = null }, Ct);

        await AssertNamedAsync(Cast.Dina);
    }

    [Fact]
    public async Task Someone_named_who_never_could_read_the_project_stays_and_is_asked()
    {
        long air = await Workspace.CreateTeamAsync("Air");
        await NameAsync(Cast.Omar);

        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = air, PersonId = Cast.Omar.Id, Role = TeamRole.Lead }, Ct);
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = air, PersonId = Cast.Omar.Id, Role = TeamRole.Member }, Ct);
        await Workspace.Admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = Cast.ArtId, ParentId = null }, Ct);
        await RemoveMemberAsync(Cast.Omar);
        await SetVisibilityAsync(ItemVisibility.Private);

        await AssertNamedAsync(Cast.Omar);
        long task = await Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        await Mona.RequestApprovalAsync(task, Sami);
        Assert.Contains((await Cast.Omar.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables[0].Reviewers, reviewer => reviewer.Person.Id == Cast.Omar.Id);
    }

    [Fact]
    public async Task A_deactivated_person_keeps_both_places_until_they_leave_the_team()
    {
        await NameAsync(Cast.Dina);

        await Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(Cast.Dina.Id, Ct);
        await AssertNamedAsync(Cast.Dina);

        await Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Dina.Id, Ct);
        await AssertNamedAsync();
    }

    [Fact]
    public async Task A_stored_Follower_who_may_not_read_the_project_is_left_out_of_a_task_made_from_the_template_and_named()
    {
        await NameAsync(Cast.Omar, Cast.Dina);

        TaskFromTemplate made = await Templates.MakeAsync(Mona, _template);

        Assert.Equal(["Omar Haddad"], made.LeftOut.Followers);
        Assert.Equal([Cast.Dina.Id], (await Mona.Tasks.GetTaskAsync(made.TaskId, Ct)).Followers.Select(follower => follower.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Cast.Omar.Tasks.GetTaskAsync(made.TaskId, Ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Leaving_the_team_while_the_other_way_to_read_the_project_goes_drops_the_Required_reviewer(bool isMadePrivate)
    {
        await SetVisibilityAsync(isMadePrivate ? ItemVisibility.Public : ItemVisibility.Private);
        if (!isMadePrivate)
            await AddMemberAsync(Cast.Omar);

        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.ArtId, PersonId = Cast.Omar.Id, Role = TeamRole.Member }, Ct);
        await RequireAsync(Cast.Omar, Cast.Dina);

        RivalChange leaving = new($"SELECT 1 FROM people WHERE id = {Cast.Omar.Id} FOR NO KEY UPDATE",
            db => db.TeamMemberships.Where(membership => membership.TeamId == Cast.ArtId && membership.PersonId == Cast.Omar.Id).ExecuteDeleteAsync(Ct));
        await leaving.GoFirstAsync(Workspace.Server, () => isMadePrivate ? SetVisibilityAsync(ItemVisibility.Private) : RemoveMemberAsync(Cast.Omar));

        Assert.Equal([Cast.Dina.Id], await RequiredAsync());
    }

    [Fact]
    public async Task A_team_that_moves_while_its_project_turns_Private_drops_the_Required_reviewer_who_read_it_from_above()
    {
        await SetVisibilityAsync(ItemVisibility.Public);
        await RequireAsync(Cast.Lina, Cast.Dina);

        RivalChange move = new($"LOCK TABLE teams IN EXCLUSIVE MODE",
            db => db.Teams.Where(team => team.Id == Cast.ArtId).ExecuteUpdateAsync(setters => setters.SetProperty(team => team.ParentId, (long?)null), Ct));
        await move.GoFirstAsync(Workspace.Server, () => SetVisibilityAsync(ItemVisibility.Private));

        Assert.Equal([Cast.Dina.Id], await RequiredAsync());
    }

    private protected override async Task PrepareAsync()
    {
        _template = await Templates.CreateAsync("Launch");
        await SetVisibilityAsync(ItemVisibility.Private);
    }

    private Task AddMemberAsync(TestWorkspace.Member person) => Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = Cast.ProjectId, PersonId = person.Id }, Ct);

    private Task RemoveMemberAsync(TestWorkspace.Member person) => Mona.Projects.RemoveMemberAsync(new ProjectMemberForm { ProjectId = Cast.ProjectId, PersonId = person.Id }, Ct);

    /// <summary>Changes the project's Visibility, confirming that Omar and Lina may lose their places.</summary>
    private Task SetVisibilityAsync(ItemVisibility visibility) =>
        Mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = Cast.ProjectId, Visibility = visibility, Losses = new StandingLossAnswer { ListedPersonIds = [Cast.Omar.Id, Cast.Lina.Id] } }, Ct);

    /// <summary>Makes <paramref name="people" /> the project's Required reviewers and the Followers of every task of its template.</summary>
    private async Task NameAsync(params TestWorkspace.Member[] people)
    {
        List<long> ids = people.Select(person => person.Id).ToList();
        await RequireAsync(people);
        await Templates.SaveAsync((Mona, _template), tasks => tasks.ForEach(task => task.FollowerIds = ids.ToList()));
    }

    private Task RequireAsync(params TestWorkspace.Member[] people) =>
        Sami.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, RequiredReviewerIds = people.Select(person => person.Id).ToList() }, Ct);

    /// <summary>The ids of the project's Required reviewers, in order.</summary>
    private async Task<long[]> RequiredAsync()
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        return await db.ProjectRequiredReviewers.Where(rule => rule.ProjectId == Cast.ProjectId).Select(rule => rule.PersonId).Order().ToArrayAsync(Ct);
    }

    private async Task AssertNamedAsync(params TestWorkspace.Member[] people)
    {
        long[] expected = people.Select(person => person.Id).Order().ToArray();
        Assert.Equal(expected, await RequiredAsync());
        TaskTemplateForm form = await Templates.FormAsync(Workspace.Admin, _template);
        Assert.Equal(3, form.Tasks.Count);
        Assert.All(form.Tasks, task => Assert.Equal(expected, task.FollowerIds.Order()));
    }

    private async Task<int> RuleChangesAsync() =>
        (await Workspace.Server.Api<IProjectOverviewService>(Workspace.Admin.Browser).GetActivityAsync(Cast.ProjectId, Ct)).Count(entry => entry.Kind == ProjectActivityKind.ReviewRulesChanged);

    private async Task<TaskDetail> UseTemplateAsync() => await Mona.Tasks.GetTaskAsync(await Templates.UseAsync(Mona, _template), Ct);
}
