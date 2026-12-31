using Hasana.Application.Activity;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What is expected on the tasks of Task templates, and on the tasks made from them, repeated and duplicated.</summary>
public sealed class ExpectedInTemplateTests(PostgresContainer postgres) : TaskTemplateTestsBase(postgres)
{
    private long _figma;

    [Fact]
    public async Task A_template_keeps_a_list_that_a_save_changes_in_place()
    {
        long id = await Templates.CreateOfAsync(Expecting(new TemplateExpectedForm { KindId = _figma, Note = " Three sizes " }, Named("Copy", ExpectedApprover.Person(Sami.Id)), Named("Source", ExpectedApprover.Team(Cast.StudioId)), Named("Sign-off", ExpectedApprover.ASKER)));

        IReadOnlyList<ExpectedDeliverableView> saved = await ItemsAsync(id);
        Assert.Equal([("", "Figma file", "Three sizes", null), ("Copy", null, "", "Sami Nasser"), ("Source", null, "", "Studio"), ("Sign-off", null, "", "")], saved.Select(item => (item.Name, item.Kind?.Name, item.Note, item.Approver?.Name)));
        Assert.Equal([null, ExpectedApprover.Person(Sami.Id), ExpectedApprover.Team(Cast.StudioId), ExpectedApprover.ASKER], saved.Select(item => item.Approver?.Who));

        await Templates.SaveAsync((Sami, id), tasks =>
        {
            tasks[0].Expected.RemoveAt(2);
            (tasks[0].Expected[0].Name, tasks[0].Expected[0].Approver) = ("Hero", ExpectedApprover.ASKER);
            tasks[1].Expected.Add(Named("Draft", null));
        });

        IReadOnlyList<ExpectedDeliverableView> changed = await ItemsAsync(id);
        Assert.Equal([(saved[0].Id, "Hero"), (saved[1].Id, "Copy"), (saved[3].Id, "Sign-off")], changed.Select(item => (item.Id, item.Name)));
        Assert.Equal(ExpectedApprover.ASKER, changed[0].Approver?.Who);
        Assert.Equal("Draft", Assert.Single((await Templates.Of(Mona).GetTemplateAsync(id, Ct)).Tasks[1].Expected).Name);
    }

    [Fact]
    public async Task A_template_refuses_what_no_task_could_expect()
    {
        long unoffered = await Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.PullRequest);
        long id = await Templates.CreateAsync("Launch");
        (Refusal Expected, TemplateExpectedForm[] Items)[] cases =
        [
            (Refusal.MissingExpectedDeliverableName, [Named(" ", null)]),
            (Refusal.DeliverableNameTooLong, [Named(new string('a', ExpectedDeliverableBase.MAX_NAME_LENGTH + 1), null)]),
            (Refusal.ExpectedDeliverableNoteTooLong, [new TemplateExpectedForm { Name = "Hero", Note = new string('a', ExpectedDeliverableBase.MAX_NOTE_LENGTH + 1) }]),
            (Refusal.UnknownDeliverableKind, [new TemplateExpectedForm { KindId = unoffered }]),
            (Refusal.ReviewReviewerNotAllowed, [Named("Hero", ExpectedApprover.Person(TestWorkspace.UNKNOWN_ID))]),
            (Refusal.ReviewReviewerNotAllowed, [Named("Hero", ExpectedApprover.SOMEBODY)]),
            (Refusal.UnknownTemplateRole, [Named("Hero", ExpectedApprover.Role(1))]),
            (Refusal.ExpectedDeliverableLimitReached, Numbered(ExpectedDeliverable.MAX_PER_TASK + 1)),
        ];

        foreach ((Refusal expected, TemplateExpectedForm[] items) in cases)
            await TestWorkspace.AssertRefusedAsync(expected, () => Templates.SaveAsync((Mona, id), tasks => tasks[0].Expected = [.. items]));

        Assert.Empty(await ItemsAsync(id));
    }

    [Fact]
    public async Task What_a_template_offers_depends_on_its_team_and_only_whoever_changes_it_reads_it()
    {
        long id = await Templates.CreateAsync("Launch");

        ExpectedDeliverableOptions options = await Templates.Of(Mona).GetExpectedOptionsAsync(id, Ct);

        Assert.Contains("Figma file", options.Kinds.Select(kind => kind.Name));
        Assert.Contains("Mona Al-Saud", options.Approvers.Select(person => person.Name));
        Assert.Contains("Studio", options.Teams.Select(team => team.Name));
        Assert.Equal((true, 0), (options.CanNameAsker, options.Roles.Count));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Templates.Of(Cast.Omar).GetExpectedOptionsAsync(id, Ct));
    }

    [Fact]
    public async Task A_task_from_a_template_starts_with_all_twenty_in_order_and_nothing_delivered()
    {
        long id = await Templates.CreateOfAsync(Expecting(Numbered(ExpectedDeliverable.MAX_PER_TASK)), new TemplateTaskForm { Key = -1, Depth = 1, Name = "Write", Expected = [Named("Draft", null)] });

        TaskDetail task = await ReadAsync(await Templates.UseAsync(Mona, id));

        Assert.Equal(Numbered(ExpectedDeliverable.MAX_PER_TASK).Select(item => item.Name), (await ItemsAsync(id)).Select(item => item.Name));
        Assert.Equal(Numbered(ExpectedDeliverable.MAX_PER_TASK).Select(item => item.Name), task.Expected.Items.Select(item => item.Name));
        Assert.All(task.Expected.Items, item => Assert.Equal(ExpectedState.Missing, item.State));
        Assert.Equal("Draft", Assert.Single((await ReadAsync(task.Subtasks[0].Id)).Expected.Items).Name);
    }

    [Fact]
    public async Task Whoever_asks_is_worked_out_as_the_task_stands_and_is_never_its_assignee()
    {
        long id = await Templates.CreateOfAsync(Expecting(Named("Hero", ExpectedApprover.ASKER)));
        long task = await Templates.UseAsync(Mona, id);

        Assert.Equal((ExpectedApprover.ASKER, "Mona Al-Saud"), await ApproverAsync(task));

        await Mona.AssignAsync(task, Mona.Id);
        Assert.Equal((ExpectedApprover.ASKER, null), await ApproverAsync(task));

        await Sami.AssignAsync(task, Mona.Id);
        await Sami.AssignAsync(task, Cast.Dina.Id);
        Assert.Equal((ExpectedApprover.ASKER, "Sami Nasser"), await ApproverAsync(task));
    }

    [Fact]
    public async Task What_whoever_asks_approves_is_asked_of_whoever_asks_each_time()
    {
        long task = await Templates.UseAsync(Mona, await Templates.CreateOfAsync(Expecting(Named("Hero", ExpectedApprover.ASKER))));
        await Mona.AssignAsync(task, Cast.Dina.Id);
        long hero = Assert.Single((await ReadAsync(task)).Expected.Items).Id;
        Assert.Equal([Mona.Id], (await Cast.Dina.Reviews.GetRequestOptionsAsync(task, Ct)).Approvers.Select(person => person.Id));
        await Cast.Dina.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { ExpectedId = hero, ReviewerIds = [Mona.Id] }] }, Ct);
        DeliverableView asked = Assert.Single((await ReadAsync(task)).Review!.Deliverables);
        await Mona.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = asked.Id, Round = 1, Revision = asked.Rounds[^1].Revision, Verdict = Verdict.RequestChanges, Comment = "Too small" }, Ct);

        await Sami.AssignAsync(task, Mona.Id);
        await Sami.AssignAsync(task, Cast.Dina.Id);
        await Cast.Dina.Reviews.ResubmitAsync(new ResubmitForm { TaskId = task, DeliverableId = asked.Id }, Ct);

        Assert.Equal([Sami.Id], Assert.Single((await ReadAsync(task)).Review!.Deliverables).Reviewers.Select(reviewer => reviewer.Person.Id));
        Assert.DoesNotContain((await Workspace.Server.Api<ITaskActivityService>(Mona.Browser).GetActivityAsync(new TaskActivityQuery { ItemId = task, Mode = FeedMode.All }, Ct)).Items, entry => entry.Kind == ActivityKind.ExpectedApproverReplaced);
    }

    [Fact]
    public async Task An_approver_who_is_gone_leaves_the_item_to_need_an_approval_from_somebody()
    {
        TestWorkspace.Member rami = await Workspace.AddPersonToAsync("Rami Saleh", (Cast.ArtId, TeamRole.Member));
        long design = await Workspace.CreateTeamAsync("Design");
        long print = await Workspace.CreateTeamAsync("Print");
        long id = await Templates.CreateOfAsync(Expecting(Named("Hero", ExpectedApprover.Person(rami.Id)), Named("Copy", ExpectedApprover.Team(design)), Named("Poster", ExpectedApprover.Team(print))));
        ITeamRemovalService removals = Workspace.Server.Api<ITeamRemovalService>(Workspace.Admin.Browser);
        Assert.Equal("Launch", Assert.Single((await removals.CheckAsync(design, TeamRemoval.Delete, Ct)).Uses.TemplatesAndForms).Name);

        await Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(rami.Id, Ct);
        await removals.DeleteAsync(design, Ct);
        await removals.RetireAsync(print, Ct);
        await Templates.SaveAsync((Mona, id), tasks => tasks[0].Expected[0].Note = "Three sizes");

        Assert.Equal([ExpectedApprover.Person(rami.Id), ExpectedApprover.SOMEBODY, ExpectedApprover.Team(print)], (await ItemsAsync(id)).Select(item => item.Approver?.Who));
        Assert.Equal([true, false, true], (await ItemsAsync(id)).Select(item => item.Approver?.IsGone));
        TaskDetail task = await ReadAsync(await Templates.UseAsync(Mona, id));
        Assert.Equal(3, task.Expected.Items.Count);
        Assert.All(task.Expected.Items, item => Assert.Equal((true, true), (item.Approver is not null, item.ApproverNow is null)));
    }

    [Fact]
    public async Task An_item_whose_kind_is_no_longer_offered_or_gone_stays_in_the_template_and_in_what_is_made_from_it()
    {
        long id = await Templates.CreateOfAsync(Expecting(new TemplateExpectedForm { KindId = _figma, Note = "Hero" }));

        await Sami.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Id = _figma, Name = "Figma file", IsOffered = false }, Ct);
        await Templates.SaveAsync((Mona, id), tasks => tasks[0].Expected[0].Note = "Hero page");
        Assert.Equal(("Hero page", _figma), await MadeAsync(id));

        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.DeliverableKinds.Where(kind => kind.Id == _figma).ExecuteDeleteAsync(Ct);

        await Templates.SaveAsync((Mona, id), tasks => tasks[0].Expected[0].Note = "Hero sheet");
        Assert.Equal(("Hero sheet", null), await MadeAsync(id));

        async Task<(string, long?)> MadeAsync(long templateId)
        {
            ExpectedDeliverableView item = Assert.Single((await ReadAsync(await Templates.UseAsync(Mona, templateId))).Expected.Items);
            return (item.Note, item.Kind?.Id);
        }
    }

    [Fact]
    public async Task What_is_made_anew_has_the_kind_that_counts_and_what_is_on_a_task_keeps_its_own()
    {
        long own = await Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);
        await Sami.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Id = own, Name = "Art page" }, Ct);
        TemplateTaskForm launch = Expecting(new TemplateExpectedForm { KindId = own });
        (launch.DueAfter, launch.Repeat) = (2, RepeatPatternForm.Of(new RepeatPattern(RepeatKind.Weekly, RepeatUnit.Day, 1, [DayOfWeek.Monday])));
        long id = await Templates.CreateOfAsync(launch);
        long task = await Templates.UseAsync(Mona, id);
        long other = await Mona.CreateProjectAsync("Second", Cast.ArtId);

        await Sami.Teams.FollowUpperDeliverableKindAsync(Cast.ArtId, own, Ct);

        long counting = (await Sami.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind is { IsBuiltIn: true, Carries: DeliverableCarries.Link }).Id;
        Assert.NotEqual(own, counting);
        long copied = (await Templates.Of(Mona).CopyTemplateAsync(new CopyTaskTemplateForm { TemplateId = id, ProjectId = other }, Ct)).TemplateId;
        long kept = (await Templates.Of(Mona).SaveTaskAsTemplateAsync(new TaskAsTemplateForm { TaskId = task, ProjectId = Cast.ProjectId, Name = "Kept" }, Ct)).TemplateId;
        Assert.Equal([counting, counting], new[] { await ItemsAsync(copied), await ItemsAsync(kept) }.Select(items => Assert.Single(items).Kind?.Id));
        long used = await Templates.UseAsync(Mona, id);
        long duplicate = await Workspace.Server.Api<ITaskCopyService>(Mona.Browser).DuplicateAsync(new DuplicateTaskForm { TaskId = task, Name = "Second" }, Ct);
        await Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
        foreach ((long taskId, long expected) in new[] { (used, counting), (duplicate, counting), (await RepeatedAsync(task), counting), (task, own) })
            Assert.Equal(expected, Assert.Single((await ReadAsync(taskId)).Expected.Items).Kind?.Id);
    }

    [Fact]
    public async Task An_item_goes_without_a_name_and_a_kind_only_when_it_had_neither()
    {
        long id = await Templates.CreateOfAsync(Expecting(Named("Hero", null)));

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingExpectedDeliverableName, () => Templates.SaveAsync((Mona, id), tasks => (tasks[0].Expected[0].Name, tasks[0].Expected[0].HasSavedName) = ("", false)));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingExpectedDeliverableName, () => Templates.SaveAsync((Mona, id), tasks => tasks[0].Expected.Add(new TemplateExpectedForm { Id = TestWorkspace.UNKNOWN_ID })));

        Assert.Equal("Hero", Assert.Single(await ItemsAsync(id)).Name);
    }

    [Fact]
    public async Task An_approver_the_task_is_then_given_to_stays_whether_saved_between_or_not()
    {
        TemplateTaskForm launch = Expecting(Named("Hero", ExpectedApprover.Person(Sami.Id)));
        launch.Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId);
        long together = await Templates.CreateOfAsync(launch);
        long apart = await Templates.CreateOfAsync(Expecting(Named("Hero", ExpectedApprover.Person(Sami.Id))));
        await Templates.SaveAsync((Mona, apart), tasks => tasks[0].Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId));

        foreach (long id in new[] { together, apart })
            Assert.Equal(ExpectedApprover.Person(Sami.Id), Assert.Single(await ItemsAsync(id)).Approver?.Who);
    }

    [Fact]
    public async Task Deleting_a_team_that_only_approves_reaches_the_open_pages_and_an_open_editor_is_told_of_the_change()
    {
        long design = await Workspace.CreateTeamAsync("Design");
        long id = await Templates.CreateOfAsync(Expecting(Named("Hero", ExpectedApprover.Team(design))));
        TaskTemplateForm open = TaskTemplateForm.From(await Templates.Of(Mona).GetTemplateAsync(id, Ct));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Workspace.Server.ChangeFeed(Mona.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, Cast.ProjectId), signal.SignalAsync);

        await Workspace.Server.Api<ITeamRemovalService>(Workspace.Admin.Browser).DeleteAsync(design, Ct);

        await signal.WaitAsync();
        await TestWorkspace.AssertRefusedAsync(Refusal.TaskTemplateSavedMeanwhile, () => Templates.Of(Mona).ChangeTemplateAsync(open, Ct));
        Assert.False((await Templates.Of(Mona).GetTemplateAsync(id, Ct)).LastChange?.IsCreation);
    }

    [Fact]
    public async Task On_a_task_whoever_asks_stays_through_a_change_and_is_not_named_anew()
    {
        long task = await Templates.UseAsync(Mona, await Templates.CreateOfAsync(Expecting(Named("Hero", ExpectedApprover.ASKER))));
        ExpectedDeliverableForm form = ExpectedDeliverableForm.From(Assert.Single((await ReadAsync(task)).Expected.Items), task);
        form.Note = "Three sizes";

        await Expected(Mona).SaveAsync(form, Ct);

        Assert.Equal((ExpectedApprover.ASKER, "Mona Al-Saud"), await ApproverAsync(task));
        foreach (ExpectedApprover approver in new[] { ExpectedApprover.ASKER, ExpectedApprover.SOMEBODY, ExpectedApprover.Role(1) })
            await TestWorkspace.AssertRefusedAsync(Refusal.ReviewReviewerNotAllowed, () => Expected(Mona).SaveAsync(new ExpectedDeliverableForm { TaskId = task, Name = "Copy", Approver = approver }, Ct));
    }

    [Fact]
    public async Task A_task_saved_as_a_template_and_a_template_copied_to_another_project_take_the_list_along()
    {
        long task = await StartedAsync();
        long other = await Mona.CreateProjectAsync("Second", Cast.ArtId);

        SavedTaskTemplate saved = await Templates.Of(Mona).SaveTaskAsTemplateAsync(new TaskAsTemplateForm { TaskId = task, ProjectId = Cast.ProjectId, Name = "Kept" }, Ct);
        SavedTaskTemplate copied = await Templates.Of(Mona).CopyTemplateAsync(new CopyTaskTemplateForm { TemplateId = saved.TemplateId, ProjectId = other }, Ct);

        foreach (long id in new[] { saved.TemplateId, copied.TemplateId })
            Assert.Equal([("Hero", _figma, ExpectedApprover.ASKER), ("Copy", null, ExpectedApprover.Person(Sami.Id)), ("Source", null, null)], (await ItemsAsync(id)).Select(item => (item.Name, item.Kind?.Id, item.Approver?.Who)));
    }

    [Fact]
    public async Task A_duplicate_and_the_next_Recurring_copy_start_with_every_item_missing()
    {
        long task = await StartedAsync();
        long duplicate = await Workspace.Server.Api<ITaskCopyService>(Mona.Browser).DuplicateAsync(new DuplicateTaskForm { TaskId = task, Name = "Second" }, Ct);
        await Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);

        foreach (long copy in new[] { duplicate, await RepeatedAsync(task) })
        {
            IReadOnlyList<ExpectedDeliverableView> items = (await ReadAsync(copy)).Expected.Items;
            Assert.Equal([("Hero", _figma, ExpectedApprover.ASKER), ("Copy", null, ExpectedApprover.Person(Sami.Id)), ("Source", null, null)], items.Select(item => (item.Name, item.Kind?.Id, item.Approver?.Who)));
            Assert.All(items, item => Assert.Equal((ExpectedState.Missing, ""), (item.State, item.NotNeededReason)));
        }

        Assert.Equal([ExpectedState.Missing, ExpectedState.NotNeeded, ExpectedState.Delivered], (await ReadAsync(task)).Expected.Items.Select(item => item.State));
    }

    private protected override async Task PrepareAsync()
    {
        await Sami.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Name = "Figma file" }, Ct);
        _figma = (await Sami.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind.Name == "Figma file").Id;
    }

    private static TemplateTaskForm Expecting(params TemplateExpectedForm[] items) => new() { Name = "Launch", Expected = [.. items] };

    private static TemplateExpectedForm Named(string name, ExpectedApprover? approver) => new() { Name = name, Approver = approver };

    private static TemplateExpectedForm[] Numbered(int count) => Enumerable.Range(1, count).Select(number => Named($"Frame {number}", null)).ToArray();

    private static IExpectedDeliverableService Expected(TestWorkspace.Member member) => member.Server.Api<IExpectedDeliverableService>(member.Browser);

    /// <summary>A weekly task with Hero to approve by whoever asks, Copy by Sami and Not needed, and Source delivered.</summary>
    private async Task<long> StartedAsync()
    {
        TemplateTaskForm launch = Expecting(new TemplateExpectedForm { Name = "Hero", KindId = _figma, Approver = ExpectedApprover.ASKER }, Named("Copy", ExpectedApprover.Person(Sami.Id)), Named("Source", null));
        (launch.DueAfter, launch.Repeat) = (2, RepeatPatternForm.Of(new RepeatPattern(RepeatKind.Weekly, RepeatUnit.Day, 1, [DayOfWeek.Monday])));
        long task = await Templates.UseAsync(Mona, await Templates.CreateOfAsync(launch));
        IReadOnlyList<ExpectedDeliverableView> items = (await ReadAsync(task)).Expected.Items;
        await Expected(Mona).MarkNotNeededAsync(new NotNeededForm { Expected = new ExpectedDeliverableKey(task, items[1].Id), Reason = "The page is gone" }, Ct);
        await Expected(Mona).HandOverAsync(new HandOverForm(new ExpectedDeliverableKey(task, items[2].Id)), Ct);
        return task;
    }

    private Task<TaskDetail> ReadAsync(long taskId) => Mona.Tasks.GetTaskAsync(taskId, Ct);

    /// <summary>What is expected on the task that the template with <paramref name="id" /> makes.</summary>
    private async Task<IReadOnlyList<ExpectedDeliverableView>> ItemsAsync(long id) => (await Templates.Of(Mona).GetTemplateAsync(id, Ct)).Tasks[0].Expected;

    /// <summary>Who is to approve the one item of the task, and the name of whoever that is now.</summary>
    private async Task<(ExpectedApprover?, string?)> ApproverAsync(long taskId)
    {
        ExpectedDeliverableView item = Assert.Single((await ReadAsync(taskId)).Expected.Items);
        return (item.Approver?.Who, item.ApproverNow?.Name);
    }

    private async Task<long> RepeatedAsync(long taskId)
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        return await db.TaskActivities.Where(entry => entry.Kind == ActivityKind.CreatedByRepeat && entry.TargetId == taskId).Select(entry => entry.TaskId).SingleAsync(Ct);
    }
}
