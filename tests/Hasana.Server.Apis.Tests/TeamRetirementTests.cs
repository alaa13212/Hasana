using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Forms;
using Hasana.Application.Goals;
using Hasana.Application.HomePages;
using Hasana.Application.Intake;
using Hasana.Application.Mentions;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Application.Filtering;
using Hasana.Domain.Goals;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>When a workspace admin can retire a team, what a retired team still has and what is refused of it, and how it comes back.</summary>
public sealed class TeamRetirementTests(PostgresContainer postgres) : TeamRemovalTestsBase(postgres)
{
    private const int RACES = 6;

    [Fact]
    public async Task What_is_open_in_the_team_is_named_and_keeps_it_from_being_retired()
    {
        FilmTeam film = await AddFilmAsync();
        long editing = await Workspace.CreateTeamAsync("Editing", film.Id);
        long project = await film.Huda.CreateProjectAsync("Trailer", film.Id);
        long goal = await Api<IGoalService>(film.Huda).CreateGoalAsync(GoalOf("Win a prize", film.Id), Ct);
        long task = await film.Huda.QuickAddAsync(project, "Shoot");
        long poster = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        long colour = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Colour");
        await Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = poster, Deliverables = [new DeliverableForm { TeamId = film.Id }] }, Ct);
        await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = colour, Question = "Which red?", TeamId = film.Id }, Ct);

        IReadOnlyList<(TeamHindranceKind, int, string)> refused = await HindrancesAsync(Refusal.TeamHasOpenWork, () => Removals.RetireAsync(film.Id, Ct));

        Assert.Equal(
        [
            (TeamHindranceKind.TeamsInUse, 1, "Editing"), (TeamHindranceKind.ActiveProjects, 1, "Trailer"), (TeamHindranceKind.OpenGoals, 1, "Win a prize"), (TeamHindranceKind.OpenTasks, 1, "Shoot"),
            (TeamHindranceKind.OpenReviews, 1, "Poster"), (TeamHindranceKind.OpenDecisions, 1, "Colour"),
        ], refused);
        Assert.Equal(refused, Told((await Removals.CheckAsync(film.Id, TeamRemoval.Retire, Ct)).Hindrances));

        await Removals.RetireAsync(editing, Ct);
        await CloseAsync(film.Huda, task);
        await CompleteAsync(film.Huda, (project, true));
        await Api<IGoalStatusUpdateService>(film.Huda).CloseAsync(new GoalClosingForm { GoalId = goal, Result = GoalStatus.Achieved }, Ct);
        await Cast.Mona.Reviews.CancelRequestAsync(poster, Ct);
        DecisionRequestView request = (await Cast.Mona.Tasks.GetTaskAsync(colour, Ct)).DecisionRequests!.Single();
        await Cast.Mona.DecisionRequests.WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = colour, DecisionRequestId = request.Id }, Ct);
        await Removals.RetireAsync(film.Id, Ct);

        Assert.True((await FindTeamAsync(film.Id)).IsRetired);
    }

    [Fact]
    public async Task Admins_alone_retire_a_team_and_bring_it_back_and_the_change_list_says_both()
    {
        FilmTeam film = await AddFilmAsync();
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => RemovalsOf(film.Huda).RetireAsync(film.Id, Ct));

        await Removals.RetireAsync(film.Id, Ct);
        await Removals.RetireAsync(film.Id, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => RemovalsOf(film.Huda).BringBackAsync(film.Id, Ct));
        await Removals.BringBackAsync(film.Id, Ct);
        await Removals.BringBackAsync(film.Id, Ct);

        Assert.False((await FindTeamAsync(film.Id)).IsRetired);
        Assert.Equal([("Film Retired", "Film InUse"), ("Film InUse", "Film Retired")], await ChangeListAsync());
    }

    [Fact]
    public async Task A_team_comes_back_only_under_a_team_in_use()
    {
        FilmTeam film = await AddFilmAsync();
        long editing = await Workspace.CreateTeamAsync("Editing", film.Id);
        await Removals.RetireAsync(editing, Ct);
        await Removals.RetireAsync(film.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ParentTeamRetired, () => Removals.BringBackAsync(editing, Ct));
        await Removals.BringBackAsync(film.Id, Ct);
        await Removals.BringBackAsync(editing, Ct);

        Assert.False((await FindTeamAsync(editing)).IsRetired);
    }

    [Fact]
    public async Task Every_way_to_give_a_retired_team_work_is_refused()
    {
        FilmTeam film = await AddFilmAsync();
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Cut the trailer");
        long editing = await Workspace.CreateTeamAsync("Editing");
        await Removals.RetireAsync(film.Id, Ct);

        (string Way, Func<Task> Give)[] ways =
        [
            ("assign", () => Cast.Dina.AssignTeamAsync(task, film.Id)),
            ("hand off", async () =>
            {
                await Cast.Dina.AssignAsync(task, Cast.Mona.Id);
                await Cast.Mona.HandOffAsync(task, film.Id);
            }),
            ("forward", async () =>
            {
                await Cast.Dina.AssignTeamAsync(task, Cast.ArtId);
                await Api<IIntakeService>(Cast.Dina).ForwardAsync(new SendToTeamForm { TaskId = task, TeamId = film.Id }, Ct);
            }),
            ("project", () => film.Huda.CreateProjectAsync("Trailer", film.Id)),
            ("portfolio", () => Api<IPortfolioService>(film.Huda).CreatePortfolioAsync(new NewPortfolioForm { Name = "Films", TeamId = film.Id }, Ct)),
            ("goal", () => Api<IGoalService>(film.Huda).CreateGoalAsync(GoalOf("Win a prize", film.Id), Ct)),
            ("project template", () => Api<IProjectTemplateService>(film.Huda).CreateTemplateAsync(new NewProjectTemplateForm { Name = "Shoot", TeamId = film.Id }, Ct)),
            ("sub-team", () => Workspace.Admin.Teams.CreateTeamAsync(new NewTeamForm { Name = "Sound", ParentId = film.Id }, Ct)),
            ("moved team", () => Workspace.Admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = editing, ParentId = film.Id }, Ct)),
            ("review", () => Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { TeamId = film.Id }] }, Ct)),
            ("decision", () => Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which red?", TeamId = film.Id }, Ct)),
            ("Rule", () => Rules.MakeAsync(("Send films on", RuleCast.Added), RuleCast.SendTo(film.Id))),
            ("Form", () => Forms.OpenAsync(content => content.Target = new FormTarget(film.Id))),
            ("Task template", () => Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch", Assignee = TemplateAssignee.Team(film.Id) })),
        ];
        List<(string, Refusal?)> outcomes = [];
        foreach ((string way, Func<Task> give) in ways)
            outcomes.Add((way, await TestWorkspace.OutcomeAsync(give)));

        Assert.Equal(ways.Select(way => (way.Way, (Refusal?)Refusal.TeamRetired)), outcomes);
        Assert.DoesNotContain(film.Id, (await Cast.Dina.Tasks.GetDestinationsAsync(task, Ct)).Select(team => team.Id));
    }

    [Fact]
    public async Task Many_tasks_given_to_a_retired_team_are_refused_for_the_team_and_not_each_for_itself()
    {
        FilmTeam film = await AddFilmAsync();
        List<long> tasks = [await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster"), await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Colour")];
        await Removals.RetireAsync(film.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.TeamRetired, () => Api<ISelectionService>(Cast.Dina).AssignAsync(new SelectionAssignmentForm { TaskIds = tasks, TeamId = film.Id }, Ct));
    }

    [Fact]
    public async Task A_Rule_that_assigns_someone_in_a_retired_team_says_the_team_is_retired_and_not_that_they_left_it()
    {
        FilmTeam film = await AddFilmAsync();
        long project = await film.Huda.CreateProjectAsync("Trailer", film.Id);
        long rule = await Rules.MakeAsync(film.Huda, new RuleForm { Holder = RuleHolder.OfProject(project), Name = "To Rana", Trigger = RuleCast.Added, Actions = [RuleCast.AssignTo(film.Rana)] });
        await CompleteAsync(film.Huda, (project, true));
        await Removals.RetireAsync(film.Id, Ct);

        RuleFault fault = Assert.Single((await Rules.Of(film.Huda).GetRulesAsync(project, Ct)).Rules.Single(item => item.Id == rule).Faults);

        Assert.Equal((RuleThing.Person, RuleFaultReason.Retired, "Rana Aziz"), (fault.Part.Thing, fault.Reason, fault.Name));
    }

    [Fact]
    public async Task A_copy_of_a_repeating_task_gives_a_retired_team_nothing()
    {
        FilmTeam film = await AddFilmAsync();
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Weekly reel");
        long cut = await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Cut" }, Ct);
        await Cast.Dina.AssignTeamAsync(cut, film.Id);
        await SetStatusAsync(film.Huda, (cut, WorkStatus.Done));
        await Cast.Dina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, new DateOnly(2027, 1, 10)), Ct);
        await Cast.Mona.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = task, Kind = RepeatKind.WorkingDays }, Ct);
        await Removals.RetireAsync(film.Id, Ct);

        await SetStatusAsync(Cast.Mona, (task, WorkStatus.Done));

        await using HasanaDbContext db = Workspace.OpenDatabase();
        TaskItem copy = await db.Tasks.AsNoTracking().SingleAsync(other => other.Name == "Cut" && other.Id != cut, Ct);
        Assert.Equal((null, null), (copy.AssigneeTeamId, copy.AssigneeId));
    }

    [Fact]
    public async Task A_retired_team_is_not_suggested_to_mention_nor_among_its_peoples_teams_on_Home()
    {
        FilmTeam film = await AddFilmAsync();
        Assert.Contains("Film", await SeenAsync());

        await Removals.RetireAsync(film.Id, Ct);
        Assert.Empty(await SeenAsync());

        await Removals.BringBackAsync(film.Id, Ct);
        Assert.Equal(["Film", "Film"], await SeenAsync());

        async Task<IReadOnlyList<string>> SeenAsync() =>
        [
            .. (await Api<IMentionService>(film.Huda).SuggestAsync(new MentionSuggestForm { Text = "Film" }, Ct)).Where(item => item.Link.Kind == MentionKind.Team).Select(item => item.Name),
            .. (await Api<IWidgetNumbersService>(film.Huda).GetTeamsAsync(new WidgetTeamsQuery(), Ct)).Select(numbers => numbers.TeamName),
        ];
    }

    [Fact]
    public async Task A_person_of_a_retired_team_alone_is_assigned_nothing_through_it()
    {
        FilmTeam film = await AddFilmAsync();
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Cut the trailer");
        await Removals.RetireAsync(film.Id, Ct);

        Refusal? outcome = await TestWorkspace.OutcomeAsync(() => Cast.Dina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = film.Rana.Id, TeamId = film.Id }, Ct));

        Assert.Equal(Refusal.TeamRetired, outcome);
        Assert.Null((await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Assignee);
    }

    [Fact]
    public async Task A_closed_task_of_a_retired_team_reopens_once_it_is_assigned_to_another_team_or_the_team_is_back()
    {
        FilmTeam film = await AddFilmAsync();
        (long moved, long kept) = (await ClosedInAsync(film.Id, "Moved"), await ClosedInAsync(film.Id, "Kept"));
        long elsewhere = await ClosedInAsync(Cast.ArtId, "Elsewhere");
        await Removals.RetireAsync(film.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.TeamRetired, () => SetStatusAsync(Cast.Mona, (moved, WorkStatus.ToDo)));
        Assert.Equal(Refusal.ClosedTaskNotSentToTeam, await TestWorkspace.OutcomeAsync(() => Cast.Dina.AssignTeamAsync(elsewhere, Cast.StudioId)));
        await film.Huda.AssignTeamAsync(moved, Cast.ArtId);
        TaskDetail assigned = await Cast.Mona.Tasks.GetTaskAsync(moved, Ct);
        Assert.Equal((Cast.ArtId, WorkStatus.Done), (assigned.AssigneeTeam!.Id, assigned.Status));
        Assert.DoesNotContain(moved, (await Api<IIntakeService>(Cast.Dina).GetIntakeAsync(new IntakeQuery { TeamId = Cast.ArtId }, Ct)).SelectMany(group => group.Tasks).Select(item => item.Id));
        await SetStatusAsync(Cast.Dina, (moved, WorkStatus.ToDo));
        Assert.Equal(WorkStatus.ToDo, (await Cast.Mona.Tasks.GetTaskAsync(moved, Ct)).Status);

        await Removals.BringBackAsync(film.Id, Ct);
        await SetStatusAsync(Cast.Dina, (kept, WorkStatus.ToDo));
        Assert.Equal((film.Id, WorkStatus.ToDo), ((await Cast.Mona.Tasks.GetTaskAsync(kept, Ct)).AssigneeTeam!.Id, (await Cast.Mona.Tasks.GetTaskAsync(kept, Ct)).Status));
    }

    [Fact]
    public async Task Its_projects_goals_and_people_stay_and_read_as_before_and_reopen_only_once_it_is_back()
    {
        FilmTeam film = await AddFilmAsync();
        long project = await film.Huda.CreateProjectAsync("Secret cut", (film.Id, ItemVisibility.Private));
        long goal = await Api<IGoalService>(film.Huda).CreateGoalAsync(GoalOf("Win a prize", film.Id), Ct);
        await CompleteAsync(film.Huda, (project, true));
        await Api<IGoalStatusUpdateService>(film.Huda).CloseAsync(new GoalClosingForm { GoalId = goal, Result = GoalStatus.Achieved }, Ct);
        await Removals.RetireAsync(film.Id, Ct);

        Assert.Equal("Secret cut", (await film.Rana.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project }, Ct)).Name);
        Assert.Equal([film.Huda.Id, film.Rana.Id], (await film.Rana.Teams.GetMembersAsync(film.Id, Ct)).Select(member => member.PersonId));
        Assert.Empty(await Api<IWidgetNumbersService>(film.Rana).GetTeamsAsync(new WidgetTeamsQuery(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamRetired, () => CompleteAsync(film.Huda, (project, false)));
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamRetired, () => Api<IGoalStatusUpdateService>(film.Huda).ReopenAsync(goal, Ct));

        await Removals.BringBackAsync(film.Id, Ct);
        await CompleteAsync(film.Huda, (project, false));
        await Api<IGoalStatusUpdateService>(film.Huda).ReopenAsync(goal, Ct);
        Assert.Single(await Api<IWidgetNumbersService>(film.Rana).GetTeamsAsync(new WidgetTeamsQuery(), Ct));
    }

    [Fact]
    public async Task Its_own_forms_close_with_it_and_those_open_before_open_again()
    {
        FilmTeam film = await AddFilmAsync();
        long project = await film.Huda.CreateProjectAsync("Requests", film.Id);
        IFormService forms = Forms.Of(film.Huda);
        long open = await forms.CreateFormAsync(new NewFormForm { ProjectId = project, Name = "Open" }, Ct);
        long shut = await forms.CreateFormAsync(new NewFormForm { ProjectId = project, Name = "Shut" }, Ct);
        await forms.SetAudienceAsync(new FormAudienceForm { FormId = open, Audience = FormAudience.Organisation }, Ct);
        Guid key = (await forms.GetFormAsync(open, Ct)).LinkKey;
        Guid shutKey = (await forms.GetFormAsync(shut, Ct)).LinkKey;
        await CompleteAsync(film.Huda, (project, true));
        await Removals.RetireAsync(film.Id, Ct);

        Assert.NotNull(await TestWorkspace.OutcomeAsync(() => Forms.Of(Cast.Omar).GetOpenFormAsync(key, Ct)));

        await Removals.BringBackAsync(film.Id, Ct);
        await CompleteAsync(film.Huda, (project, false));
        Assert.Equal("Open", (await Forms.Of(Cast.Omar).GetOpenFormAsync(key, Ct)).Name);
        Assert.NotNull(await TestWorkspace.OutcomeAsync(() => Forms.Of(Cast.Omar).GetOpenFormAsync(shutKey, Ct)));
    }

    [Fact]
    public async Task Its_Form_requirement_holds_nobody_while_it_is_retired_and_a_Rule_on_its_form_still_works()
    {
        FilmTeam film = await AddFilmAsync();
        long project = await film.Huda.CreateProjectAsync("Requests", film.Id);
        IFormService forms = Forms.Of(film.Huda);
        long form = await forms.CreateFormAsync(new NewFormForm { ProjectId = project, Name = "Shoot" }, Ct);
        await forms.SetAudienceAsync(new FormAudienceForm { FormId = form, Audience = FormAudience.Organisation }, Ct);
        await forms.SetOfferedAsync(new FormOfferForm { FormId = form, IsOffered = true }, Ct);
        await film.Huda.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = film.Id, IsFormRequired = true, DispatcherIds = null }, Ct);
        await Rules.MakeAsync(Cast.Mona, new RuleForm
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            Name = "Begin",
            Trigger = RuleCast.Added,
            Conditions = FormCast.Where(FilterOperator.IsNot, form),
            Actions = [RuleCast.Set(WorkStatus.InProgress)],
        });
        long poster = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        await Assert.ThrowsAsync<FormRequiredException>(() => Cast.Dina.AssignTeamAsync(poster, film.Id));

        await CompleteAsync(film.Huda, (project, true));
        await Removals.RetireAsync(film.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.TeamRetired, () => Cast.Dina.AssignTeamAsync(poster, film.Id));
        Assert.Equal(RuleHealth.Works, (await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules.Single().Health);

        await Removals.BringBackAsync(film.Id, Ct);
        await CompleteAsync(film.Huda, (project, false));
        await Assert.ThrowsAsync<FormRequiredException>(() => Cast.Dina.AssignTeamAsync(poster, film.Id));
    }

    [Fact]
    public async Task Rules_templates_and_forms_elsewhere_behave_as_for_a_deleted_team_until_it_is_back()
    {
        FilmTeam film = await AddFilmAsync();
        long rule = await Rules.MakeAsync(("Send films on", RuleCast.Added), RuleCast.SendTo(film.Id));
        long template = await Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch", Assignee = TemplateAssignee.Team(film.Id) });
        long form = await Forms.OpenAsync(content => content.Target = new FormTarget(film.Id));
        await Removals.RetireAsync(film.Id, Ct);

        RuleFault fault = Assert.Single((await RuleAsync()).Faults);
        Assert.Equal((RuleFaultReason.Retired, "Film"), (fault.Reason, fault.Name));
        Assert.True(Assert.Single((await Templates.Of(Cast.Mona).GetTemplateAsync(template, Ct)).Tasks).IsTeamRetired);
        Assert.Null(await TeamOfAsync(await Templates.UseAsync(Cast.Mona, template)));
        Assert.Null(await TeamOfAsync(await Forms.SendAsync((Cast.Omar, form, "A trailer"))));

        await Removals.BringBackAsync(film.Id, Ct);
        Assert.Empty((await RuleAsync()).Faults);
        Assert.Equal("Film", await TeamOfAsync(await Templates.UseAsync(Cast.Mona, template)));
        Assert.Equal("Film", await TeamOfAsync(await Forms.SendAsync((Cast.Omar, form, "Another trailer"))));

        async Task<RuleView> RuleAsync() => (await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules.Single(item => item.Id == rule);

        async Task<string?> TeamOfAsync(long task) => (await Workspace.Admin.Tasks.GetTaskAsync(task, Ct)).AssigneeTeam?.Name;
    }

    [Fact]
    public async Task A_deleted_task_of_the_team_is_not_restored_into_it_while_it_is_retired()
    {
        FilmTeam film = await AddFilmAsync();
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Cut the trailer");
        await Cast.Dina.AssignTeamAsync(task, film.Id);
        await Api<IDeletionService>(film.Huda).DeleteTaskAsync(task, Ct);
        await Removals.RetireAsync(film.Id, Ct);
        DeletedItemForm deleted = new() { Kind = DeletedKind.Task, Id = task };

        await TestWorkspace.AssertRefusedAsync(Refusal.TeamRetired, () => Api<IDeletionService>(Workspace.Admin).RestoreAsync(deleted, Ct));
        await Removals.BringBackAsync(film.Id, Ct);
        await Api<IDeletionService>(Workspace.Admin).RestoreAsync(deleted, Ct);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_deleted_task_that_waits_on_the_team_is_not_restored_while_it_is_retired(bool isDecision, bool isSubtask)
    {
        FilmTeam film = await AddFilmAsync();
        long root = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        long waiting = isSubtask ? await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = root, Name = "Colour" }, Ct) : root;
        await AskAsync(film.Id, (waiting, isDecision));
        await Api<IDeletionService>(Cast.Mona).DeleteTaskAsync(root, Ct);
        await Removals.RetireAsync(film.Id, Ct);

        await AssertRestoredOnceBackAsync(film.Id, new DeletedItemForm { Kind = DeletedKind.Task, Id = root });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_deleted_project_with_a_task_that_waits_on_the_team_is_not_restored_while_it_is_retired(bool isDecision)
    {
        FilmTeam film = await AddFilmAsync();
        await AskAsync(film.Id, (await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster"), isDecision));
        await Api<IDeletionService>(Workspace.Admin).DeleteProjectAsync(Cast.ProjectId, Ct);
        await Removals.RetireAsync(film.Id, Ct);

        await AssertRestoredOnceBackAsync(film.Id, new DeletedItemForm { Kind = DeletedKind.Project, Id = Cast.ProjectId });
    }

    [Fact]
    public async Task Closing_a_task_that_waited_on_the_team_is_undone_only_once_the_team_is_back()
    {
        FilmTeam film = await AddFilmAsync();
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        await AskAsync(film.Id, (task, true));
        Guid closing = (await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct)).UndoToken!.Value;
        await Removals.RetireAsync(film.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.TeamRetired, () => Cast.Mona.Undo.UndoAsync(closing, Ct));
        Assert.Equal(WorkStatus.Done, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Status);
        await Removals.BringBackAsync(film.Id, Ct);
        await Cast.Mona.Undo.UndoAsync(closing, Ct);
        Assert.Equal(WorkStatus.AwaitingDecision, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Status);
    }

    [Fact]
    public async Task A_review_one_of_the_teams_people_answered_is_not_asked_of_them_again_while_it_is_retired()
    {
        FilmTeam film = await AddFilmAsync();
        (long task, long deliverable) = await RoutedToRanaAsync(film);
        await film.Rana.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = deliverable, Round = 1, Verdict = Verdict.RequestChanges, Comment = "Bigger logo" }, Ct);
        await Removals.RetireAsync(film.Id, Ct);

        ResubmitForm again = new() { TaskId = task, DeliverableId = deliverable };
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamRetired, () => Cast.Mona.Reviews.ResubmitAsync(again, Ct));
        await Removals.BringBackAsync(film.Id, Ct);
        await Cast.Mona.Reviews.ResubmitAsync(again, Ct);
    }

    [Fact]
    public async Task A_change_of_a_task_that_waits_on_the_retired_team_already_is_undone()
    {
        FilmTeam film = await AddFilmAsync();
        (long task, _) = await RoutedToRanaAsync(film);
        Guid assigning = (await Cast.Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = Cast.Mona.Id, IsNoticeHeld = true }, Ct)).UndoToken!.Value;
        await using HasanaDbContext db = Workspace.OpenDatabase();
        await db.Teams.Where(team => team.Id == film.Id).ExecuteUpdateAsync(set => set.SetProperty(team => team.RetiredAt, HasanaServer.START), Ct);

        await Cast.Mona.Undo.UndoAsync(assigning, Ct);

        Assert.Null((await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Assignee);
    }

    [Fact]
    public async Task A_deleted_task_whose_ask_of_the_team_is_over_is_restored_while_it_is_retired()
    {
        FilmTeam film = await AddFilmAsync();
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        await AskAsync(film.Id, (task, false));
        await Cast.Mona.Reviews.CancelRequestAsync(task, Ct);
        await Api<IDeletionService>(Cast.Mona).DeleteTaskAsync(task, Ct);
        await Removals.RetireAsync(film.Id, Ct);

        await Api<IDeletionService>(Workspace.Admin).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, Ct);
    }

    [Fact]
    public async Task A_retired_team_that_is_empty_can_be_deleted()
    {
        FilmTeam film = await AddFilmAsync();
        await Removals.RetireAsync(film.Id, Ct);

        await Removals.DeleteAsync(film.Id, Ct);

        Assert.Equal([("Film Retired", "Film Deleted"), ("Film InUse", "Film Retired")], await ChangeListAsync());
    }

    [Fact]
    public async Task Work_that_reaches_the_team_as_it_is_retired_stops_that_or_is_refused()
    {
        for (int race = 0; race < RACES; race++)
        {
            long team = await Workspace.CreateTeamAsync($"Film {race}");
            long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Cut the trailer");
            long reopened = await ClosedInAsync(team, "Old cut");
            Task<Refusal?> retiring = Task.Run(() => TestWorkspace.OutcomeAsync(() => Removals.RetireAsync(team, Ct)), Ct);
            Task<Refusal?> assigning = Task.Run(() => TestWorkspace.OutcomeAsync(() => Cast.Dina.AssignTeamAsync(task, team)), Ct);
            Task<Refusal?> reopening = Task.Run(() => TestWorkspace.OutcomeAsync(() => SetStatusAsync(Cast.Dina, (reopened, WorkStatus.ToDo))), Ct);

            (Refusal? retired, Refusal? assigned, Refusal? opened) = (await retiring, await assigning, await reopening);

            if (retired is null)
                Assert.Equal((Refusal.TeamRetired, Refusal.TeamRetired), (assigned, opened));
            else
                Assert.True(retired == Refusal.TeamHasOpenWork && (assigned is null || opened is null));
        }
    }

    /// <summary>A closed task of the cast's project, assigned to the team with <paramref name="teamId" />.</summary>
    private async Task<long> ClosedInAsync(long teamId, string name)
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, name);
        await Cast.Dina.AssignTeamAsync(task, teamId);
        await CloseAsync(Cast.Dina, task);
        return task;
    }

    /// <summary>Has Mona ask the team for a review or a decision on the task.</summary>
    private Task AskAsync(long teamId, (long TaskId, bool IsDecision) ask) => ask.IsDecision
        ? Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = ask.TaskId, Question = "Which red?", TeamId = teamId }, Ct)
        : Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = ask.TaskId, Deliverables = [new DeliverableForm { TeamId = teamId }] }, Ct);

    /// <summary>A task whose review Mona asked of the team, and its lead gave to Rana, with the deliverable to review.</summary>
    private async Task<(long TaskId, long DeliverableId)> RoutedToRanaAsync(FilmTeam film)
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        await AskAsync(film.Id, (task, false));
        long deliverable = (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables.Single().Id;
        await film.Huda.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = task, DeliverableId = deliverable, TargetId = film.Rana.Id }, Ct);
        return (task, deliverable);
    }

    /// <summary>That <paramref name="deleted" /> is restored only once the retired team is back.</summary>
    private async Task AssertRestoredOnceBackAsync(long teamId, DeletedItemForm deleted)
    {
        IDeletionService deletions = Api<IDeletionService>(Workspace.Admin);
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamRetired, () => deletions.RestoreAsync(deleted, Ct));
        await Removals.BringBackAsync(teamId, Ct);
        await deletions.RestoreAsync(deleted, Ct);
    }

    private async Task<TeamSummary> FindTeamAsync(long teamId) => (await Workspace.Admin.Teams.GetTeamsAsync(Ct)).Teams.Single(team => team.Id == teamId);
}
