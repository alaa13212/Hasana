using Hasana.Application.Calendar;
using Hasana.Application.Decisions;
using Hasana.Application.Filtering;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>What sets off the Rules on a person's My Tasks, and that all they do is move the task there.</summary>
public sealed class MyTasksRuleStartTests(PostgresContainer postgres) : MyTasksRuleTestsBase(postgres)
{
    [Theory]
    [InlineData(RuleTriggerChoice.Any, "Today", "Today")]
    [InlineData(RuleTriggerChoice.Assigned, "Today", "")]
    [InlineData(RuleTriggerChoice.Asked, "", "Today")]
    public async Task A_rule_starts_for_what_is_newly_the_persons_and_moves_it_without_a_trace(RuleTriggerChoice choice, string? assignedTo, string? askedTo)
    {
        long today = await AddSectionAsync(Cast.Mona, "Today");
        await MakeAsync((Cast.Mona, "New", new RuleTriggerForm { Kind = RuleTriggerKind.NewlyMine, Choice = choice }), To(today));
        long given = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Given");
        long reviewed = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Reviewed");
        await Cast.Sami.AssignAsync(given, Cast.Mona.Id);
        await Cast.Sami.RequestApprovalAsync(reviewed, Cast.Mona);
        int entries = (await Rules.HistoryAsync(Cast.Mona, given)).Count;

        Assert.Equal((assignedTo, askedTo), (await PlaceAsync(Cast.Mona, given), await PlaceAsync(Cast.Mona, reviewed)));

        Assert.Equal(entries, (await Rules.HistoryAsync(Cast.Mona, given)).Count);
        Assert.Equal(string.Empty, await PlaceAsync(Cast.Sami, reviewed));
    }

    [Fact]
    public async Task A_decision_and_a_reviewer_added_later_are_newly_the_persons_and_what_was_already_theirs_is_not()
    {
        long today = await AddSectionAsync(Cast.Mona, "Today");
        long decided = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Decided");
        long reviewed = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Reviewed");
        long old = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Old");
        await Cast.Sami.RequestApprovalAsync(old, Cast.Mona, Cast.Dina);
        await Cast.Sami.RequestApprovalAsync(reviewed, Cast.Dina);
        await MakeAsync((Cast.Mona, "New", NewlyMine), To(today));

        await Cast.Sami.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = decided, Question = "Which?", DeciderId = Cast.Mona.Id }, Ct);
        await Cast.Sami.Reviews.ChangeRequestAsync(await RequestAsync(reviewed, Cast.Dina, Cast.Mona), Ct);
        await Cast.Sami.Reviews.ChangeRequestAsync(await RequestAsync(old, Cast.Mona), Ct);

        Assert.Equal(["Today", "Today", string.Empty], [await PlaceAsync(Cast.Mona, decided), await PlaceAsync(Cast.Mona, reviewed), await PlaceAsync(Cast.Mona, old)]);
    }

    [Fact]
    public async Task A_change_of_the_status_a_date_a_field_or_a_Tag_starts_a_rule_for_tasks_that_are_the_persons()
    {
        long field = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Size", Kind = CustomFieldKind.Text }, Ct);
        long rush = await Rules.AddTagToProjectAsync("Rush");
        long mine = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Mine");
        long other = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Other");
        await RuleToAsync("Doing", RuleCast.Gets(WorkStatus.InProgress));
        await RuleToAsync("Dated", new RuleTriggerForm { Kind = RuleTriggerKind.DateChanged, Date = RuleDate.Due });
        await RuleToAsync("Sized", new RuleTriggerForm { Kind = RuleTriggerKind.FieldChanged, FieldId = field });
        await RuleToAsync("Rushed", new RuleTriggerForm { Kind = RuleTriggerKind.TagAdded, Choice = RuleTriggerChoice.Chosen, TagId = rush });

        await SetAsync(Cast.Sami, (other, WorkStatus.InProgress));
        Assert.Null(await PlaceAsync(Cast.Mona, other));
        await SetAsync(Cast.Sami, (mine, WorkStatus.InProgress));
        Assert.Equal("Doing", await PlaceAsync(Cast.Mona, mine));
        await Cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(mine, new DateOnly(2026, 12, 20)), Ct);
        Assert.Equal("Dated", await PlaceAsync(Cast.Mona, mine));
        await Cast.Sami.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = mine, FieldId = field, Text = "Large" }, Ct);
        Assert.Equal("Sized", await PlaceAsync(Cast.Mona, mine));
        await Cast.Sami.Tags.AddTagAsync(new AddTagForm { TaskId = mine, TagId = rush }, Ct);
        Assert.Equal("Rushed", await PlaceAsync(Cast.Mona, mine));
    }

    [Theory]
    [InlineData(RuleTriggerKind.FieldChanged, false)]
    [InlineData(RuleTriggerKind.TagAdded, false)]
    [InlineData(RuleTriggerKind.TagRemoved, false)]
    [InlineData(RuleTriggerKind.FieldChanged, true)]
    [InlineData(RuleTriggerKind.TagAdded, true)]
    public async Task A_field_or_Tag_starts_a_rule_only_while_a_project_the_person_reads_shows_it(RuleTriggerKind kind, bool isStillRead)
    {
        long today = await AddSectionAsync(Cast.Mona, "Today");
        long project = await Cast.Lina.CreateProjectAsync("Private plans", Cast.StudioId);
        await Cast.Lina.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = project, Visibility = ItemVisibility.Private }, Ct);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        ProjectMemberForm monas = new() { ProjectId = project, PersonId = Cast.Mona.Id };
        await Cast.Lina.Projects.AddMemberAsync(monas, Ct);
        long field = await Cast.Lina.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = project, Name = "Size", Kind = CustomFieldKind.Text }, Ct);
        await Cast.Lina.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = project, Name = "Rush" }, Ct);
        long rush = await db.Tags.Where(tag => tag.Name == "Rush").Select(tag => tag.Id).SingleAsync(Ct);
        long task = await Cast.Lina.QuickAddAsync(project, "Sketch");
        await Cast.Lina.AssignAsync(task, Cast.Mona.Id);
        if (kind == RuleTriggerKind.TagRemoved)
            await Cast.Lina.Tags.AddTagAsync(new AddTagForm { TaskId = task, TagId = rush }, Ct);

        long rule = await MakeAsync((Cast.Mona, "Mine", new RuleTriggerForm { Kind = kind, FieldId = kind == RuleTriggerKind.FieldChanged ? field : null }), To(today));
        if (!isStillRead)
            await Cast.Lina.Projects.RemoveMemberAsync(monas, Ct);

        if (kind == RuleTriggerKind.FieldChanged)
            await Cast.Lina.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = field, Text = "Large" }, Ct);
        else if (kind == RuleTriggerKind.TagAdded)
            await Cast.Lina.Tags.AddTagAsync(new AddTagForm { TaskId = task, TagId = rush }, Ct);
        else
            await Cast.Lina.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = task, TagId = rush }, Ct);

        Assert.Equal(isStillRead ? "Today" : string.Empty, await PlaceAsync(Cast.Mona, task));
        Assert.Equal(isStillRead ? 1 : 0, (await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = rule }, Ct)).Runs.Count);
    }

    [Fact]
    public async Task A_team_asked_to_route_a_review_newly_asks_its_routers_and_not_a_reviewer_waited_for_already()
    {
        long monas = await AddSectionAsync(Cast.Mona, "Today");
        long linas = await AddSectionAsync(Cast.Lina, "Today");
        long task = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Sketch");
        await Cast.Sami.RequestApprovalAsync(task, Cast.Mona);
        await MakeAsync((Cast.Mona, "New", NewlyMine), To(monas));
        await MakeAsync((Cast.Lina, "New", NewlyMine), To(linas));

        RequestApprovalForm request = await RequestAsync(task, Cast.Mona);
        request.Deliverables[0].TeamId = Cast.StudioId;
        await Cast.Sami.Reviews.ChangeRequestAsync(request, Ct);

        Assert.Equal((string.Empty, "Today"), (await PlaceAsync(Cast.Mona, task), await PlaceAsync(Cast.Lina, task)));
    }

    [Fact]
    public async Task A_task_that_comes_back_starts_a_rule_that_keeps_its_mark_and_puts_it_on_top_of_the_section_it_is_in()
    {
        long today = await AddSectionAsync(Cast.Mona, "Today");
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch");
        long above = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Above");
        await Work(Cast.Mona).MoveAsync(new MoveMyTaskForm { TaskId = task, SectionId = today }, Ct);
        await MakeAsync((Cast.Mona, "Back", new RuleTriggerForm { Kind = RuleTriggerKind.BackToMe }), To(today));
        await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which?", DeciderId = Cast.Sami.Id }, Ct);
        await Work(Cast.Mona).MoveAsync(new MoveMyTaskForm { TaskId = above, SectionId = today }, Ct);
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        DecisionRequestView request = (await Cast.Sami.Tasks.GetTaskAsync(task, Ct)).DecisionRequests!.Single();
        await Cast.Sami.DecisionRequests.DecideAsync(new DecideForm { TaskId = task, DecisionRequestId = request.Id, Version = request.Version, Outcome = DecisionOutcome.Answered, Answer = "Flat" }, Ct);
        await Rules.RunAsync();
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal([task, above], await YourMoveAsync(Cast.Mona, "Today"));
        Assert.True(await IsBackAsync(task));

        await Work(Cast.Mona).MoveAsync(new MoveMyTaskForm { TaskId = task, SectionId = today }, Ct);
        Assert.False(await IsBackAsync(task));
    }

    [Fact]
    public async Task A_rule_leaves_alone_subtasks_and_what_another_rule_gave_until_the_matching_switch_is_on()
    {
        long today = await AddSectionAsync(Cast.Mona, "Today");
        long rule = await MakeAsync((Cast.Mona, "New", NewlyMine), To(today));
        await Rules.MakeAsync(("Give", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.AssignTo(Cast.Mona));
        long parent = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Parent");

        Assert.Equal((string.Empty, string.Empty), await GiveAsync("first"));
        await SwitchAsync(form => form.CanRunOnSubtasks = true);
        Assert.Equal(("Today", string.Empty), await GiveAsync("second"));
        await SwitchAsync(form => form.CanBeSetOffByRules = true);
        Assert.Equal(("Today", "Today"), await GiveAsync("third"));

        async Task SwitchAsync(Action<RuleForm> change)
        {
            RuleForm form = RuleForm.From(Assert.Single(await MineAsync(Cast.Mona), item => item.Id == rule), RuleHolder.OfPerson(Cast.Mona.Id));
            change(form);
            await Rules.MakeAsync(Cast.Mona, form);
        }

        async Task<(string? Subtask, string? ByRule)> GiveAsync(string name)
        {
            long part = await Cast.Sami.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = name }, Ct);
            await Cast.Sami.AssignAsync(part, Cast.Mona.Id);
            long given = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, name);
            await SetAsync(Cast.Sami, (given, WorkStatus.InProgress));
            return (await PlaceAsync(Cast.Mona, part), await PlaceAsync(Cast.Mona, given));
        }
    }

    [Fact]
    public async Task What_a_rule_does_starts_no_rule_and_the_last_that_matches_decides()
    {
        long first = await AddSectionAsync(Cast.Mona, "First");
        await MakeAsync((Cast.Mona, "One", NewlyMine), To(first));
        RuleForm narrow = FormOf((Cast.Mona, "Two", NewlyMine), ToRecent);
        narrow.Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.IsNotEmpty }] };
        await Rules.MakeAsync(Cast.Mona, narrow);
        long dated = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Dated");
        long plain = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Plain");
        await Cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(dated, new DateOnly(2026, 12, 20)), Ct);

        await Cast.Sami.AssignAsync(dated, Cast.Mona.Id);
        await Cast.Sami.AssignAsync(plain, Cast.Mona.Id);

        Assert.Equal((string.Empty, "First"), (await PlaceAsync(Cast.Mona, dated), await PlaceAsync(Cast.Mona, plain)));
        Assert.Equal(0, await Rules.CountWaitingAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_day_counted_from_a_Due_date_or_a_Review_due_date_starts_a_rule_once_for_the_one_it_is_for(bool isReview)
    {
        long today = await AddSectionAsync(Cast.Mona, "Today");
        await MakeAsync((Cast.Mona, "Due", RuleCast.Comes(isReview ? RuleDate.ReviewDue : RuleDate.Due, RuleDay.ON_THE_DATE)), To(today));
        await MakeAsync((Cast.Mona, "Other", RuleCast.Comes(isReview ? RuleDate.Due : RuleDate.ReviewDue, RuleDay.ON_THE_DATE)), ToRecent);
        long task = isReview ? await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Sketch") : await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch");
        long others = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Others");
        DateOnly due = new(2026, 12, 10);
        foreach (long dated in new[] { task, others })
        {
            if (isReview)
                await Cast.Sami.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = dated, Deliverables = [new DeliverableForm { ReviewerIds = [dated == task ? Cast.Mona.Id : Cast.Dina.Id], DueDate = due }] }, Ct);
            else
                await Cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(dated, due), Ct);
        }

        Assert.Empty(await CheckAsync(9));
        Assert.Equal(["Due"], await CheckAsync(10));
        Assert.Empty(await CheckAsync(10));
        Assert.Empty(await CheckAsync(11));
    }

    [Fact]
    public async Task A_Review_due_date_of_a_routed_review_waits_only_for_the_rules_of_the_routers_who_did_not_ask()
    {
        DateOnly due = new(2026, 12, 10);
        RuleTriggerForm comes = RuleCast.Comes(RuleDate.ReviewDue, RuleDay.ON_THE_DATE);
        long task = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Sketch");
        long studios = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Studio's");
        foreach ((long asked, long teamId) in new[] { (task, Cast.ArtId), (studios, Cast.StudioId) })
            await Cast.Sami.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = asked, Deliverables = [new DeliverableForm { TeamId = teamId, DueDate = due }] }, Ct);

        await MakeAsync((Cast.Sami, "Author", comes), ToRecent);
        await MakeAsync((Cast.Lina, "Routes the other", comes), ToRecent);

        Assert.Equal([studios], await WaitingAsync());

        await MakeAsync((Cast.Dina, "Router", comes), ToRecent);
        Assert.Equal([task, studios], (await WaitingAsync()).Order());
        Assert.Equal(["Router", "Routes the other"], (await CheckAsync(10)).Order());
        Assert.Empty(await WaitingAsync());

        async Task<List<long>> WaitingAsync()
        {
            await using AsyncServiceScope scope = Cast.Workspace.Server.Services.CreateAsyncScope();
            WorkingCalendar calendar = await scope.ServiceProvider.GetRequiredService<IWorkingCalendarService>().ReadCalendarAsync(Cast.Workspace.Server.Clock, Ct);
            return await (await scope.ServiceProvider.GetRequiredService<IRuleDates>().QueryTasksWaitingAsync(new RuleTiming(RuleDate.ReviewDue, RuleDay.ON_THE_DATE), new DaysToStart(new DaySpan(due, due), calendar), Ct)).ToListAsync(Ct);
        }
    }

    [Fact]
    public async Task A_day_that_passed_before_the_task_was_the_persons_starts_nothing()
    {
        await MakeAsync((Cast.Mona, "Due", RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE)), ToRecent);
        long task = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Sketch");
        await Cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, new DateOnly(2026, 12, 9)), Ct);
        Cast.MoveTo(new DateOnly(2026, 12, 10));
        await Cast.Sami.AssignAsync(task, Cast.Mona.Id);

        Assert.Empty(await CheckAsync(10));
    }

    [Fact]
    public async Task The_rules_of_a_deactivated_person_wait_until_they_are_active_again()
    {
        long today = await AddSectionAsync(Cast.Mona, "Today");
        await MakeAsync((Cast.Mona, "Doing", RuleCast.Gets(null)), To(today));
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch");

        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Mona.Id, Ct);
        await SetAsync(Cast.Sami, (task, WorkStatus.InProgress));
        Assert.Equal(0, await Rules.CountWaitingAsync());

        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        await db.People.Where(person => person.Id == Cast.Mona.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, (DateTimeOffset?)null), Ct);
        await SetAsync(Cast.Sami, (task, WorkStatus.ToDo));
        await Rules.RunAsync();
        Assert.Equal(today, (await db.MyTaskPlaces.SingleAsync(place => place.TaskId == task, Ct)).SectionId);
    }

    [Fact]
    public async Task A_rule_whose_person_is_deactivated_in_the_middle_of_its_run_does_nothing_more()
    {
        long today = await AddSectionAsync(Cast.Mona, "Today");
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch");
        long rule = await MakeAsync((Cast.Mona, "Doing", RuleCast.Gets(null)), To(today));
        await using (await FailingWrites.OfMyTasksAsync(Cast))
        {
            await SetAsync(Cast.Sami, (task, WorkStatus.InProgress));
            await Rules.RunUntilFailedAsync(1);
        }

        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Mona.Id, Ct);
        await Rules.RunAsync();

        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.False(await db.MyTaskPlaces.AnyAsync(place => place.TaskId == task && place.SectionId == today, Ct));
        Assert.Equal(nameof(Refusal.RulePersonDeactivated), await db.RuleRuns.Where(run => run.RuleId == rule).SelectMany(run => run.Actions).Select(action => action.SkippedFor).SingleAsync(Ct));
    }

    /// <summary>Has Mona make a Rule that moves to a new section of the same name.</summary>
    private async Task RuleToAsync(string name, RuleTriggerForm trigger) => await MakeAsync((Cast.Mona, name, trigger), To(await AddSectionAsync(Cast.Mona, name)));

    private async Task<bool> IsBackAsync(long taskId) => (await Work(Cast.Mona).GetMyTasksAsync(new MyTasksQuery(), Ct)).YourMove.Single(row => row.Task.Id == taskId).IsBack;

    /// <summary>The request for approval on the task as it is, asked of <paramref name="reviewers" />.</summary>
    private async Task<RequestApprovalForm> RequestAsync(long taskId, params TestWorkspace.Member[] reviewers) =>
        new() { TaskId = taskId, Deliverables = [new DeliverableForm { Id = await Cast.Sami.FirstDeliverableIdAsync(taskId), ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() }] };

    /// <summary>The names of the Rules a check starts on the morning of a day of December.</summary>
    private async Task<IReadOnlyList<string>> CheckAsync(int day)
    {
        Cast.MoveTo(new DateOnly(2026, 12, day));
        await Cast.Workspace.Server.RunCheckAsync<RuleDateWorker>();
        return await Rules.TakeWaitingAsync();
    }
}
