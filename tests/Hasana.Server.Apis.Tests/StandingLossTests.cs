using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a change of a project's Visibility or team asks before people lose their Project role or required review.</summary>
public sealed class StandingLossTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _sara = null!;
    private long _marketing;
    private long _design;
    private long _project;

    private IProjectOverviewService Overviews => _workspace.Server.Api<IProjectOverviewService>(_lina.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _marketing = await _workspace.CreateTeamAsync("Marketing");
        _design = await _workspace.CreateTeamAsync("Design");
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (_marketing, TeamRole.Lead));
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _lina.Id, Role = TeamRole.Member }, Ct);
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_marketing, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _sara = await _workspace.AddPersonAsync("Sara Nasser");
        _project = await _lina.CreateProjectAsync("Spring release", _marketing);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Making_a_project_Private_first_names_who_loses_what_and_changes_nothing()
    {
        await GiveAsync(_omar, "Designer");
        await GiveAsync(_mona, "Producer");
        await RequireAsync(_omar, _sara, _mona);
        int recorded = (await ActivityAsync()).Count;

        IReadOnlyList<StandingLoss> losses = await AssertAskedAsync(() => MakePrivateAsync());

        Assert.Equal([(_omar.Id, "Designer", true), (_sara.Id, null, true)], losses.Select(loss => (loss.Person.Id, loss.RoleLabel, loss.IsRequiredReviewer)));
        Assert.Equal(ItemVisibility.Public, (await SettingsAsync()).Visibility);
        Assert.Equal(recorded, (await ActivityAsync()).Count);
        await AssertNamedAsync([_mona, _omar], [_mona, _omar, _sara]);
    }

    [Fact]
    public async Task Those_added_as_Project_members_keep_both_and_are_told_once()
    {
        await GiveAsync(_omar, "Designer");
        await RequireAsync(_omar, _sara);

        await MakePrivateAsync(Answer(true, _omar, _sara));

        Assert.Equal(ItemVisibility.Private, (await SettingsAsync()).Visibility);
        await AssertNamedAsync([_omar], [_omar, _sara]);
        Assert.Equal([_omar.Id, _sara.Id], await MemberIdsAsync());
        Assert.Equal("Spring release", (await _omar.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).Name);
        Assert.Single(await _workspace.Server.Api<IInboxService>(_omar.Browser).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.AddedToProject);
    }

    [Fact]
    public async Task Without_the_offer_the_role_and_the_required_review_go()
    {
        await GiveAsync(_omar, "Designer");
        await RequireAsync(_omar, _mona);

        await MakePrivateAsync(Answer(false, _omar));

        await AssertNamedAsync([], [_mona]);
        Assert.Empty(await MemberIdsAsync());
    }

    [Fact]
    public async Task Someone_the_question_did_not_list_has_it_asked_again_with_everyone()
    {
        await GiveAsync(_omar, "Designer");
        await RequireAsync(_sara);

        IReadOnlyList<StandingLoss> losses = await AssertAskedAsync(() => MakePrivateAsync(Answer(true, _omar)));

        Assert.Equal([_omar.Id, _sara.Id], losses.Select(loss => loss.Person.Id));
        Assert.Equal(ItemVisibility.Public, (await SettingsAsync()).Visibility);
        Assert.Empty(await MemberIdsAsync());
    }

    [Fact]
    public async Task Someone_listed_who_loses_nothing_any_more_is_not_added()
    {
        await GiveAsync(_omar, "Designer");

        await MakePrivateAsync(Answer(true, _omar, _sara));

        Assert.Equal([_omar.Id], await MemberIdsAsync());
    }

    [Fact]
    public async Task Someone_who_leaves_the_team_meanwhile_has_the_question_asked()
    {
        await RequireAsync(_mona);
        RivalChange leaving = new($"SELECT 1 FROM people WHERE id = {_mona.Id} FOR NO KEY UPDATE",
            db => db.TeamMemberships.Where(membership => membership.PersonId == _mona.Id).ExecuteDeleteAsync(Ct));

        IReadOnlyList<StandingLoss> losses = [];
        await leaving.GoFirstAsync(_workspace.Server, async () => losses = await AssertAskedAsync(() => MakePrivateAsync()));

        Assert.Equal(_mona.Id, Assert.Single(losses).Person.Id);
        Assert.Equal(ItemVisibility.Public, (await SettingsAsync()).Visibility);
    }

    [Fact]
    public async Task A_deactivated_Required_reviewer_who_is_kept_stays_one()
    {
        await RequireAsync(_omar);
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_omar.Id, Ct);

        Assert.Equal(_omar.Id, Assert.Single(await AssertAskedAsync(() => MakePrivateAsync())).Person.Id);
        await MakePrivateAsync(Answer(true, _omar));

        await AssertNamedAsync([], [_omar]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_Private_project_that_goes_to_another_team_names_who_loses_what_and_keeps_them_when_asked_to(bool isKept)
    {
        await MakePrivateAsync();
        await GiveAsync(_mona, "Producer");
        await RequireAsync(_mona, _lina);

        StandingLoss found = Assert.Single(await _lina.Projects.GetTeamChangeLossesAsync(_project, _design, Ct));
        Assert.Equal((_mona.Id, "Producer", true), (found.Person.Id, found.RoleLabel, found.IsRequiredReviewer));
        Assert.Equal(found, Assert.Single(await AssertAskedAsync(() => MoveAsync())));
        Assert.Equal(_marketing, (await SettingsAsync()).TeamId);

        await MoveAsync(Answer(isKept, _mona));

        Assert.Equal(_design, (await SettingsAsync()).TeamId);
        await AssertNamedAsync(isKept ? [_mona] : [], isKept ? [_lina, _mona] : [_lina]);
    }

    [Fact]
    public async Task A_Public_project_goes_to_another_team_without_a_loss()
    {
        await GiveAsync(_mona, "Producer");
        await RequireAsync(_mona, _omar);

        Assert.Empty(await _lina.Projects.GetTeamChangeLossesAsync(_project, _design, Ct));
        await MoveAsync();

        await AssertNamedAsync([_mona], [_mona, _omar]);
    }

    [Fact]
    public async Task Only_whoever_may_move_the_project_sees_who_would_lose_what()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _mona.Projects.GetTeamChangeLossesAsync(_project, _design, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _omar.Projects.GetTeamChangeLossesAsync(_project, _design, Ct));
        await MakePrivateAsync();
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.Projects.GetTeamChangeLossesAsync(_project, _design, Ct));
    }

    private static StandingLossAnswer Answer(bool shouldAddAsMembers, params TestWorkspace.Member[] listed) =>
        new() { ListedPersonIds = listed.Select(person => person.Id).ToList(), ShouldAddAsMembers = shouldAddAsMembers };

    private static async Task<IReadOnlyList<StandingLoss>> AssertAskedAsync(Func<Task> change) => (await Assert.ThrowsAsync<UnconfirmedStandingLossException>(change)).Losses;

    private Task MakePrivateAsync(StandingLossAnswer? losses = null) =>
        _lina.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = ItemVisibility.Private, Losses = losses }, Ct);

    private Task MoveAsync(StandingLossAnswer? losses = null) => _lina.Projects.SetTeamAsync(new ProjectTeamForm { ProjectId = _project, TeamId = _design, Losses = losses }, Ct);

    private Task GiveAsync(TestWorkspace.Member person, string label) =>
        _workspace.Server.Api<IProjectRoleService>(_lina.Browser).SetRoleAsync(new ProjectRoleForm { ProjectId = _project, PersonId = person.Id, Label = label }, Ct);

    private Task RequireAsync(params TestWorkspace.Member[] people) =>
        _lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, RequiredReviewerIds = people.Select(person => person.Id).ToList() }, Ct);

    private Task<ProjectSettings> SettingsAsync() => _lina.Projects.GetProjectSettingsAsync(_project, Ct);

    private async Task<long[]> MemberIdsAsync() => (await _lina.Projects.GetMembersAsync(_project, Ct)).Select(member => member.PersonId).ToArray();

    private Task<IReadOnlyList<ProjectActivityView>> ActivityAsync() => Overviews.GetActivityAsync(_project, Ct);

    private async Task AssertNamedAsync(TestWorkspace.Member[] withRole, TestWorkspace.Member[] required)
    {
        Assert.Equal(withRole.Select(person => person.Id).Order(), (await Overviews.GetOverviewAsync(_project, Ct)).Roles.Where(role => role.Label.Length > 0).Select(role => role.Person.Id).Order());
        Assert.Equal(required.Select(person => person.Id).Order(), (await _lina.Projects.GetReviewRulesAsync(_project, Ct)).RequiredReviewers.Select(person => person.Id).Order());
    }
}
