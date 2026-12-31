using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Forms;
using Hasana.Application.Goals;
using Hasana.Application.Portfolios;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Application.TeamSources;
using Hasana.Application.Views;
using Hasana.Domain.Forms;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>When a workspace admin can delete a team, and what goes with it.</summary>
public sealed class TeamDeletionTests(PostgresContainer postgres) : TeamRemovalTestsBase(postgres)
{
    private const int RACES = 6;

    [Fact]
    public async Task A_team_is_deleted_by_admins_alone_and_the_change_list_says_so()
    {
        FilmTeam film = await AddFilmAsync();
        foreach (TestWorkspace.Member denied in new[] { film.Huda, film.Rana, Cast.Lina })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => RemovalsOf(denied).CheckAsync(film.Id, TeamRemoval.Delete, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => RemovalsOf(denied).DeleteAsync(film.Id, Ct));
        }

        Assert.True((await Removals.CheckAsync(film.Id, TeamRemoval.Delete, Ct)).IsClear);
        await Removals.DeleteAsync(film.Id, Ct);

        TeamList left = await Workspace.Admin.Teams.GetTeamsAsync(Ct);
        Assert.DoesNotContain(film.Id, left.Teams.Select(team => team.Id));
        Assert.Equal([("Film InUse", "Film Deleted")], await ChangeListAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Removals.DeleteAsync(film.Id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Removals.CheckAsync(film.Id, TeamRemoval.Delete, Ct));
    }

    [Fact]
    public async Task What_the_team_has_is_named_and_keeps_it_from_being_deleted()
    {
        FilmTeam film = await AddFilmAsync();
        await Workspace.CreateTeamAsync("Editing", film.Id);
        long project = await film.Huda.CreateProjectAsync("Trailer", film.Id);
        await film.Huda.CreateProjectAsync("Secret cut", (film.Id, ItemVisibility.Private));
        await Api<IPortfolioService>(film.Huda).CreatePortfolioAsync(new NewPortfolioForm { Name = "Films", TeamId = film.Id }, Ct);
        await Api<IGoalService>(film.Huda).CreateGoalAsync(GoalOf("Win a prize", film.Id), Ct);
        await Api<IProjectTemplateService>(film.Huda).CreateTemplateAsync(new NewProjectTemplateForm { Name = "Shoot", TeamId = film.Id }, Ct);
        long open = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Cut the trailer");
        long closed = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Old cut");
        foreach (long task in new[] { open, closed })
            await Cast.Dina.AssignTeamAsync(task, film.Id);

        await CloseAsync(Cast.Dina, closed);
        long gone = await film.Huda.QuickAddAsync(project, "Gone");
        await film.Huda.AssignTeamAsync(gone, film.Id);
        await Api<IDeletionService>(film.Huda).DeleteTaskAsync(gone, Ct);

        IReadOnlyList<(TeamHindranceKind, int, string)> refused = await HindrancesAsync(Refusal.TeamNotEmpty, () => Removals.DeleteAsync(film.Id, Ct));

        Assert.Equal(
        [
            (TeamHindranceKind.SubTeams, 1, "Editing"), (TeamHindranceKind.Projects, 2, "Secret cut, Trailer"), (TeamHindranceKind.Portfolios, 1, "Films"), (TeamHindranceKind.Goals, 1, "Win a prize"),
            (TeamHindranceKind.ProjectTemplates, 1, "Shoot"), (TeamHindranceKind.Tasks, 2, "Cut the trailer, Old cut"), (TeamHindranceKind.DeletedTasks, 1, "Gone"),
        ], refused);
        Assert.Equal(refused, Told((await Removals.CheckAsync(film.Id, TeamRemoval.Delete, Ct)).Hindrances));
    }

    [Fact]
    public async Task A_deleted_project_or_goal_of_the_team_is_in_the_way_until_it_is_purged()
    {
        FilmTeam film = await AddFilmAsync();
        long project = await film.Huda.CreateProjectAsync("Trailer", film.Id);
        long goal = await Api<IGoalService>(film.Huda).CreateGoalAsync(GoalOf("Win a prize", film.Id), Ct);
        await Api<IDeletionService>(film.Huda).DeleteProjectAsync(project, Ct);
        await Api<IGoalService>(film.Huda).DeleteAsync(goal, Ct);

        Assert.Equal([(TeamHindranceKind.DeletedProjects, 1, "Trailer"), (TeamHindranceKind.DeletedGoals, 1, "Win a prize")], await HindrancesAsync(Refusal.TeamNotEmpty, () => Removals.DeleteAsync(film.Id, Ct)));

        await Api<IDeletionService>(Workspace.Admin).PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = project }, Ct);
        await Api<IDeletionService>(Workspace.Admin).PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Goal, Id = goal }, Ct);
        await Removals.DeleteAsync(film.Id, Ct);
    }

    [Fact]
    public async Task A_deleted_project_template_of_the_team_is_in_the_way_until_it_is_purged()
    {
        FilmTeam film = await AddFilmAsync();
        long template = await Api<IProjectTemplateService>(film.Huda).CreateTemplateAsync(new NewProjectTemplateForm { Name = "Shoot", TeamId = film.Id }, Ct);
        await Api<IProjectTemplateService>(film.Huda).DeleteTemplateAsync(template, Ct);

        Assert.Equal([(TeamHindranceKind.DeletedProjectTemplates, 1, "Shoot")], await HindrancesAsync(Refusal.TeamNotEmpty, () => Removals.DeleteAsync(film.Id, Ct)));

        await Api<IDeletionService>(Workspace.Admin).PurgeAsync(new DeletedItemForm { Kind = DeletedKind.ProjectTemplate, Id = template }, Ct);
        await Removals.DeleteAsync(film.Id, Ct);
    }

    [Fact]
    public async Task Deleted_forms_and_templates_that_assign_to_the_team_go_untold_and_return_telling_of_it()
    {
        FilmTeam film = await AddFilmAsync();
        long template = await Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch", Assignee = TemplateAssignee.Team(film.Id) });
        long form = await Forms.OpenAsync(content => content.Target = new FormTarget(film.Id));
        await Templates.Of(Cast.Mona).DeleteTemplateAsync(template, Ct);
        await Forms.Of(Cast.Dina).DeleteFormAsync(form, Ct);
        Assert.Empty((await Removals.CheckAsync(film.Id, TeamRemoval.Delete, Ct)).Uses.TemplatesAndForms);

        await Removals.DeleteAsync(film.Id, Ct);
        await Api<IDeletionService>(Workspace.Admin).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.TaskTemplate, Id = template }, Ct);
        await Api<IDeletionService>(Workspace.Admin).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Form, Id = form }, Ct);

        Assert.Equal(TemplateAssignee.NOBODY with { DeletedTeamId = film.Id }, Assert.Single((await Templates.Of(Cast.Mona).GetTemplateAsync(template, Ct)).Tasks).Assignee);
        Assert.Equal(FormTarget.InPlaceOf(film.Id), (await Forms.Of(Cast.Dina).GetFormAsync(form, Ct)).Target);
    }

    [Fact]
    public async Task A_review_or_decision_once_asked_of_the_team_is_in_the_way_even_when_it_is_over()
    {
        FilmTeam film = await AddFilmAsync();
        long reviewed = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        long decided = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Colour");
        await Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = reviewed, Deliverables = [new DeliverableForm { TeamId = film.Id }] }, Ct);
        await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = decided, Question = "Which red?", TeamId = film.Id }, Ct);
        (TeamHindranceKind, int, string)[] inTheWay = [(TeamHindranceKind.Reviews, 1, "Poster"), (TeamHindranceKind.Decisions, 1, "Colour")];
        Assert.Equal(inTheWay, await HindrancesAsync(Refusal.TeamNotEmpty, () => Removals.DeleteAsync(film.Id, Ct)));

        await Cast.Mona.Reviews.CancelRequestAsync(reviewed, Ct);
        DecisionRequestView request = (await Cast.Mona.Tasks.GetTaskAsync(decided, Ct)).DecisionRequests!.Single();
        await Cast.Mona.DecisionRequests.WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = decided, DecisionRequestId = request.Id }, Ct);

        Assert.Equal(inTheWay, await HindrancesAsync(Refusal.TeamNotEmpty, () => Removals.DeleteAsync(film.Id, Ct)));
    }

    [Fact]
    public async Task Rules_templates_and_forms_that_name_the_team_are_told_before_and_a_Rule_then_needs_fixing()
    {
        FilmTeam film = await AddFilmAsync();
        await Rules.MakeAsync(("Send films on", RuleCast.Added), RuleCast.SendTo(film.Id));
        long template = await Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch", Assignee = TemplateAssignee.Team(film.Id) }, new TemplateTaskForm { Name = "Cut", Depth = 1, Assignee = TemplateAssignee.Team(Cast.StudioId) });
        long form = await Forms.OpenAsync(content => content.Target = new FormTarget(film.Id));

        TeamUses uses = (await Removals.CheckAsync(film.Id, TeamRemoval.Delete, Ct)).Uses;
        Assert.Equal(["Send films on"], uses.Rules.Rules.Select(rule => rule.Name));
        Assert.Equal([(TeamUseKind.Form, "Banner request"), (TeamUseKind.TaskTemplate, "Launch")], uses.TemplatesAndForms.Select(use => (use.Kind, use.Name)));
        Assert.Equal(0, uses.HiddenCount);

        await Removals.DeleteAsync(film.Id, Ct);

        Assert.Equal([TemplateAssignee.NOBODY with { DeletedTeamId = film.Id }, TemplateAssignee.Team(Cast.StudioId)], (await Templates.Of(Cast.Mona).GetTemplateAsync(template, Ct)).Tasks.Select(task => task.Assignee));
        Assert.Equal(FormTarget.InPlaceOf(film.Id), (await Forms.Of(Cast.Dina).GetFormAsync(form, Ct)).Target);
        long made = await Forms.SendAsync((Cast.Omar, form, "A trailer"));
        Assert.Null((await Cast.Omar.Tasks.GetTaskAsync(made, Ct)).AssigneeTeam);
        RuleView rule = Assert.Single((await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules);
        RuleFault fault = Assert.Single(rule.Faults);
        Assert.Equal((RuleThing.Team, "Film"), (fault.Part.Thing, fault.Name));
    }

    [Fact]
    public async Task Templates_and_forms_tell_of_the_deleted_team_until_someone_picks_again_even_nobody()
    {
        FilmTeam film = await AddFilmAsync();
        long template = await Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch", Assignee = TemplateAssignee.Team(film.Id) }, new TemplateTaskForm { Name = "Cut", Depth = 1 });
        long form = await Forms.OpenAsync(content => content.Target = new FormTarget(film.Id));
        await Removals.DeleteAsync(film.Id, Ct);

        await Templates.SaveAsync((Cast.Mona, template), tasks => (tasks[0].Name, tasks[1].Assignee) = ("Launch it", TemplateAssignee.NOBODY with { DeletedTeamId = film.Id }));
        await Forms.ChangeAsync(form, content => content.Introduction = "Tell us more");
        Assert.Equal([(TemplateAssignee.NOBODY with { DeletedTeamId = film.Id }, "Film"), (TemplateAssignee.NOBODY, null)], await AssigneesAsync());
        Assert.Equal((FormTarget.InPlaceOf(film.Id), "Film"), await TargetAsync());

        await Templates.SaveAsync((Cast.Mona, template), tasks => tasks[0].Assignee = TemplateAssignee.NOBODY);
        await Forms.ChangeAsync(form, content => content.Target = FormTarget.NOBODY);
        Assert.Equal([(TemplateAssignee.NOBODY, null), (TemplateAssignee.NOBODY, null)], await AssigneesAsync());
        Assert.Equal((FormTarget.NOBODY, null), await TargetAsync());

        await Forms.ChangeAsync(form, content => content.Target = FormTarget.InPlaceOf(film.Id));
        Assert.Equal((FormTarget.NOBODY, null), await TargetAsync());

        async Task<IEnumerable<(TemplateAssignee, string?)>> AssigneesAsync() =>
            (await Templates.Of(Cast.Mona).GetTemplateAsync(template, Ct)).Tasks.Select(task => (task.Assignee, task.DeletedTeamName));

        async Task<(FormTarget, string?)> TargetAsync()
        {
            FormBuilderView view = await Forms.Of(Cast.Dina).GetFormAsync(form, Ct);
            return (view.Target, view.DeletedTeamName);
        }
    }

    [Fact]
    public async Task Someone_whose_only_team_it_was_stops_owning_and_reading_a_Private_goal_and_nobody_is_told()
    {
        FilmTeam film = await AddFilmAsync();
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.ArtId, PersonId = film.Huda.Id, Role = TeamRole.Member }, Ct);
        IGoalService goals = Api<IGoalService>(Workspace.Admin);
        long lost = await OwnedAsync("Enter Egypt", film.Rana);
        long kept = await OwnedAsync("Win a prize", film.Huda);
        int before = await CountInboxAsync();

        await Removals.DeleteAsync(film.Id, Ct);

        Assert.Equal((null, film.Huda.Id), ((await goals.GetGoalAsync(lost, Ct)).Owner?.Id, (await goals.GetGoalAsync(kept, Ct)).Owner?.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Api<IGoalService>(film.Rana).GetGoalAsync(lost, Ct));
        Assert.Equal(before, await CountInboxAsync());

        async Task<long> OwnedAsync(string name, TestWorkspace.Member owner)
        {
            NewGoalForm form = GoalOf(name, null);
            form.Visibility = ItemVisibility.Private;
            long goal = await goals.CreateGoalAsync(form, Ct);
            await goals.SetOwnerAsync(new GoalOwnerForm { GoalId = goal, PersonId = owner.Id }, Ct);
            return goal;
        }
    }

    [Fact]
    public async Task Its_people_lose_that_team_and_nothing_else_and_nobody_is_told()
    {
        FilmTeam film = await AddFilmAsync();
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.ArtId, PersonId = film.Rana.Id, Role = TeamRole.Member }, Ct);
        int before = await CountInboxAsync();

        await Removals.DeleteAsync(film.Id, Ct);

        Assert.Contains(film.Rana.Id, (await Cast.Lina.Teams.GetMembersAsync(Cast.ArtId, Ct)).Select(member => member.PersonId));
        await film.Rana.QuickAddAsync(Cast.ProjectId, "Still at work");
        await film.Huda.Teams.GetTeamsAsync(Ct);
        Assert.Equal(before, await CountInboxAsync());
    }

    [Fact]
    public async Task Its_Intake_Rules_Named_views_policies_group_mappings_and_places_in_the_import_go_with_it()
    {
        FilmTeam film = await AddFilmAsync();
        long rule = await Rules.MakeAsync(film.Huda, new RuleForm { Holder = RuleHolder.OfIntake(film.Id), Name = "Sort", Trigger = RuleCast.Lands(), Actions = [RuleCast.ForwardTo(Cast.ArtId)] });
        long passed = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Cut the trailer");
        await using (HasanaDbContext before = Workspace.OpenDatabase())
        {
            before.Add(new RuleIntakeCause { TaskId = passed, TeamId = film.Id, RuleId = rule });
            before.Add(new RuleFieldNaming { RuleId = rule, Name = "size", Kind = CustomFieldKind.Dropdown });
            await before.SaveChangesAsync(Ct);
        }

        await film.Huda.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = film.Id, IsLeadOnly = true }, Ct);
        await Api<ITeamSourceService>(Workspace.Admin).MapGroupAsync(new GroupMappingForm { Group = "film-crew", TeamId = film.Id, Role = TeamRole.Member }, Ct);

        await Api<ISavedViewService>(film.Huda).CreateViewAsync(new NewViewForm { Target = new SavedViewTarget { Page = SavedViewPage.Intake, TeamId = film.Id }, Name = "Late" }, Ct);

        Assert.False((await Removals.CheckAsync(film.Id, TeamRemoval.Delete, Ct)).Uses.Rules.HasAny);
        await Removals.DeleteAsync(film.Id, Ct);

        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.False(await db.Rules.AnyAsync(Ct));
        Assert.False(await db.RuleIntakeCauses.AnyAsync(Ct));
        Assert.False(await db.RuleFieldNamings.AnyAsync(Ct));
        Assert.False(await db.TeamPolicyChanges.AnyAsync(Ct));
        Assert.False(await db.SavedViews.AnyAsync(Ct));
        Assert.Empty((await Api<ITeamSourceService>(Workspace.Admin).GetAsync(Ct)).Mappings);
    }

    [Fact]
    public async Task Histories_keep_the_name_of_a_team_that_a_task_passed_through()
    {
        FilmTeam film = await AddFilmAsync();
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Cut the trailer");
        await Cast.Dina.AssignTeamAsync(task, film.Id);
        await film.Huda.AssignTeamAsync(task, Cast.ArtId);

        await Removals.DeleteAsync(film.Id, Ct);

        IReadOnlyList<Application.Activity.ActivityView> history = await Rules.HistoryAsync(Cast.Mona, task);
        Assert.Contains("Film", string.Join('\n', history.Select(entry => entry.ToString())), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Work_that_reaches_the_team_as_it_is_deleted_stops_the_deletion_or_is_refused()
    {
        for (int race = 0; race < RACES; race++)
        {
            long team = await Workspace.CreateTeamAsync($"Film {race}");
            long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Cut the trailer");
            Task<Refusal?> deleting = Task.Run(() => TestWorkspace.OutcomeAsync(() => Removals.DeleteAsync(team, Ct)), Ct);
            Task<Refusal?> assigning = Task.Run(() => TestWorkspace.OutcomeAsync(() => Cast.Dina.AssignTeamAsync(task, team)), Ct);
            Task<Refusal?> making = Task.Run(() => TestWorkspace.OutcomeAsync(() => Workspace.Admin.Teams.CreateTeamAsync(new NewTeamForm { Name = "Editing", ParentId = team }, Ct)), Ct);

            (Refusal? deleted, Refusal? assigned, Refusal? made) = (await deleting, await assigning, await making);

            Assert.Contains(deleted, new Refusal?[] { null, Refusal.TeamNotEmpty });
            if (deleted is null)
                Assert.Equal((Refusal.UnknownTeam, true), (assigned, made is not null));
            else
                Assert.True(assigned is null || made is null);
        }
    }

    private async Task<int> CountInboxAsync()
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        return await db.InboxItems.CountAsync(Ct);
    }
}
