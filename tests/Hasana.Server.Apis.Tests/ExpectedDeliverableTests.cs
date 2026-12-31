using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What is expected on a task: who may list it, what a list holds, whom a change tells and what the list outlives.</summary>
public sealed class ExpectedDeliverableTests(PostgresContainer postgres) : StudioTestsBase(postgres)
{
    [Fact]
    public async Task The_Requester_adds_changes_and_removes_what_is_expected()
    {
        long figma = await AddFigmaKindAsync();
        await SendToEngineeringAsync();

        await Expected(Cast.Mona).SaveAsync(Form(new ExpectedDeliverableForm { KindId = figma }), Ct);
        await Expected(Cast.Mona).SaveAsync(Form(" Source files "), Ct);
        IReadOnlyList<ExpectedDeliverableView> listed = (await ReadAsync(Cast.Omar)).Items;
        Assert.Equal([(string.Empty, "Figma file"), ("Source files", null)], listed.Select(item => (item.Name, item.Kind?.Name)));

        ExpectedDeliverableForm change = ExpectedDeliverableForm.From(listed[0], Cast.TaskId);
        change.Name = "Hero";
        change.Note = "Three sizes";
        change.Approver = ExpectedApprover.Person(Cast.Mona.Id);
        await Expected(Cast.Mona).SaveAsync(change, Ct);
        await Expected(Cast.Mona).RemoveAsync(new RemoveExpectedDeliverableForm(Cast.TaskId, listed[1].Id), Ct);
        await Expected(Cast.Mona).RemoveAsync(new RemoveExpectedDeliverableForm(Cast.TaskId, listed[1].Id), Ct);

        ExpectedDeliverableView left = Assert.Single((await ReadAsync(Cast.Omar)).Items);
        Assert.Equal((listed[0].Id, "Hero", "Three sizes", ExpectedApprover.Person(Cast.Mona.Id), "Mona Al-Saud"), (left.Id, left.Name, left.Note, left.Approver?.Who, left.Approver?.Name));
        change.Id = listed[1].Id;
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownExpectedDeliverable, () => Expected(Cast.Mona).SaveAsync(change, Ct));
    }

    [Fact]
    public async Task An_item_needs_a_name_only_without_a_kind_and_a_kind_the_task_offers()
    {
        long unoffered = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.PullRequest);

        Assert.Equal(
            [Refusal.MissingExpectedDeliverableName, Refusal.DeliverableNameTooLong, Refusal.ExpectedDeliverableNoteTooLong, Refusal.UnknownDeliverableKind],
            [
                await OutcomeAsync(Form(" ")), await OutcomeAsync(Form(new string('a', ExpectedDeliverable.MAX_NAME_LENGTH + 1))),
                await OutcomeAsync(Form(new ExpectedDeliverableForm { Name = "Hero", Note = new string('a', ExpectedDeliverable.MAX_NOTE_LENGTH + 1) })), await OutcomeAsync(Form(new ExpectedDeliverableForm { KindId = unoffered })),
            ]);
        Assert.Empty((await ReadAsync(Cast.Mona)).Items);
    }

    [Fact]
    public async Task A_task_lists_twenty_at_most()
    {
        for (int count = 1; count < ExpectedDeliverable.MAX_PER_TASK; count++)
            await Expected(Cast.Mona).SaveAsync(Form($"Frame {count}"), Ct);

        Refusal?[] outcomes = await Task.WhenAll(OutcomeAsync(Form("Last")), OutcomeAsync(Form("Last")));

        Assert.Equal([null, Refusal.ExpectedDeliverableLimitReached], outcomes.Order());
        Assert.Equal(ExpectedDeliverable.MAX_PER_TASK, (await ReadAsync(Cast.Mona)).Items.Count);
    }

    [Fact]
    public async Task The_person_just_before_the_assignee_may_change_the_list_and_the_assignee_and_others_may_not()
    {
        await SendToEngineeringAsync();
        await Cast.Omar.HandOffAsync(Cast.TaskId, Cast.ArtId);
        await AssertWritersAsync(Cast.Mona, Cast.Omar, Cast.Lina);

        await Cast.Lina.AcceptAsync(Cast.TaskId, Cast.Huda.Id);

        await AssertWritersAsync(Cast.Mona, Cast.Omar, Cast.Lina);
    }

    [Fact]
    public async Task Leads_and_Dispatchers_of_the_assignee_team_and_the_teams_above_may_change_the_list_also_in_the_Intake()
    {
        TestWorkspace.Member head = await Cast.Workspace.AddPersonToAsync("Dana Omar", (Cast.StudioId, TeamRole.Lead));
        TestWorkspace.Member dispatcher = await Cast.Workspace.AddPersonToAsync("Sara Nasser", (Cast.EngineeringId, TeamRole.Dispatcher));
        Assert.True((await ReadAsync(head)).CanChange);

        await Cast.Mona.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);

        Assert.False((await ReadAsync(head)).CanChange);
        await Expected(dispatcher).SaveAsync(Form("Build"), Ct);
        await AssertWritersAsync(Cast.Mona, Cast.Rami);
        Assert.Equal("Build", Assert.Single((await ReadAsync(Cast.Rami)).Items).Name);
    }

    [Fact]
    public async Task Without_a_Requester_the_creator_asks_until_somebody_assigns_the_task_to_another()
    {
        await AssertWritersAsync(Cast.Mona, Cast.Lina);

        await Cast.Huda.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await AssertWritersAsync(Cast.Mona, Cast.Lina);

        await Cast.Huda.AssignAsync(Cast.TaskId, Cast.Mona.Id);
        await AssertWritersAsync(Cast.Huda, Cast.Lina);

        await Cast.Huda.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await AssertWritersAsync(Cast.Huda, Cast.Lina);
    }

    [Fact]
    public async Task Undoing_an_assignment_gives_the_asking_side_back()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Mona.Id);
        AssignmentChangeResult given = await Cast.Huda.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = Cast.TaskId, PersonId = Cast.Lina.Id }, Ct);
        await AssertWritersAsync(Cast.Huda, Cast.Lina);

        await Cast.Huda.Undo.UndoAsync(given.UndoToken!.Value, Ct);

        await AssertWritersAsync(Cast.Mona, Cast.Lina);
    }

    [Fact]
    public async Task Whoever_gives_a_new_task_to_somebody_asks_for_it()
    {
        long task = await Cast.Mona.Tasks.CreateTaskAsync(new NewTaskForm { ProjectId = Cast.ProjectId, Name = "Ink the hero", AssigneeId = Cast.Huda.Id }, Ct);

        Assert.Equal(Cast.Mona.Id, await LastAssignerIdAsync(task));
    }

    [Fact]
    public async Task Handing_the_task_straight_to_a_person_leaves_whoever_assigned_it_asking_also_once_an_approval_returns_it()
    {
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            db.TeamMemberships.Add(new TeamMembership { TeamId = Cast.EngineeringId, PersonId = Cast.Huda.Id, Role = TeamRole.Member });
            await db.SaveChangesAsync(Ct);
        }

        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await AssertWritersAsync(Cast.Lina);

        await Cast.Huda.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = Cast.TaskId, PersonId = Cast.Omar.Id, TeamId = Cast.EngineeringId }, Ct);
        Assert.Equal((Cast.Omar.Id, Cast.Lina.Id), ((await Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Assignee!.Id, await LastAssignerIdAsync(Cast.TaskId)));
        await AssertWritersAsync(Cast.Lina, Cast.Huda, Cast.Rami);

        await Cast.Workspace.ApproveAsync(Cast.TaskId, (Cast.Omar, Cast.Huda));

        Assert.Equal(Cast.Huda.Id, (await Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Assignee!.Id);
        await AssertWritersAsync(Cast.Lina);
    }

    [Fact]
    public async Task Somebody_who_claims_a_task_does_not_ask_for_it()
    {
        await Cast.Workspace.AllowClaimingAsync(Cast.EngineeringId);
        await Cast.Mona.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);

        await Cast.Workspace.Server.Api<IIntakeService>(Cast.Omar.Browser).ClaimAsync(Cast.TaskId, Ct);

        Assert.Null(await LastAssignerIdAsync(Cast.TaskId));
        await AssertWritersAsync(Cast.Mona, Cast.Rami);
    }

    [Fact]
    public async Task The_copy_of_a_Recurring_task_is_asked_for_by_whoever_assigned_it()
    {
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await Cast.Huda.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(Cast.TaskId, new DateOnly(2026, 8, 2)), Ct);
        await Cast.Huda.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = Cast.TaskId, Kind = RepeatKind.Monthly }, Ct);

        await Cast.Huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = Cast.TaskId, Status = WorkStatus.Done }, Ct);

        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        long copy = await db.Tasks.Where(task => task.ProjectId == Cast.ProjectId).MaxAsync(task => task.Id, Ct);
        Assert.NotEqual(Cast.TaskId, copy);
        Assert.Equal(Cast.Lina.Id, await LastAssignerIdAsync(copy));
    }

    [Fact]
    public async Task A_change_made_from_an_item_somebody_else_changed_meanwhile_is_refused()
    {
        await Expected(Cast.Mona).SaveAsync(Form("Hero"), Ct);
        ExpectedDeliverableView read = (await ReadAsync(Cast.Mona)).Items[0];
        ExpectedDeliverableForm noted = ExpectedDeliverableForm.From(read, Cast.TaskId);
        noted.Note = "Three sizes";
        ExpectedDeliverableForm renamed = ExpectedDeliverableForm.From(read, Cast.TaskId);
        renamed.Name = "Hero page";

        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => Expected(Cast.Mona).SaveAsync(noted, Ct)), TestWorkspace.OutcomeAsync(() => Expected(Cast.Lina).SaveAsync(renamed, Ct)));

        Assert.Equal([null, Refusal.ExpectedDeliverableChangedMeanwhile], outcomes.Order());
        ExpectedDeliverableView left = Assert.Single((await ReadAsync(Cast.Mona)).Items);
        Assert.Equal(outcomes[0] is null ? ("Hero", "Three sizes") : ("Hero page", string.Empty), (left.Name, left.Note));
        ExpectedDeliverableForm refused = outcomes[0] is null ? renamed : noted;
        refused.Take(left.Values);
        await Expected(Cast.Mona).SaveAsync(refused, Ct);
        Assert.Equal([("Hero page", "Three sizes")], (await ReadAsync(Cast.Mona)).Items.Select(item => (item.Name, item.Note)));
    }

    [Fact]
    public async Task The_list_of_a_closed_task_changes_only_once_it_is_reopened()
    {
        await Expected(Cast.Mona).SaveAsync(Form("Hero"), Ct);
        long id = (await ReadAsync(Cast.Mona)).Items[0].Id;
        await Cast.Workspace.SetStatusDirectlyAsync(Cast.TaskId, WorkStatus.Done);

        Assert.Equal((1, false), ((await ReadAsync(Cast.Mona)).Items.Count, (await ReadAsync(Cast.Mona)).CanChange));
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskExpectedNotChanged, () => Expected(Cast.Mona).SaveAsync(Form("Logo"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskExpectedNotChanged, () => Expected(Cast.Mona).RemoveAsync(new RemoveExpectedDeliverableForm(Cast.TaskId, id), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ExpectedDeliverableChangeNotAllowed, () => Expected(Cast.Huda).SaveAsync(Form("Logo"), Ct));

        await Cast.Workspace.SetStatusDirectlyAsync(Cast.TaskId, WorkStatus.ToDo);
        await Expected(Cast.Mona).RemoveAsync(new RemoveExpectedDeliverableForm(Cast.TaskId, id), Ct);
        Assert.Empty((await ReadAsync(Cast.Mona)).Items);
    }

    [Fact]
    public async Task An_item_keeps_its_kind_and_approver_when_the_task_moves_to_another_team_and_no_longer_offers_them()
    {
        long figma = await AddFigmaKindAsync();
        await Expected(Cast.Mona).SaveAsync(Form(new ExpectedDeliverableForm { KindId = figma, Approver = ExpectedApprover.Person(Cast.Huda.Id) }), Ct);
        await SendToEngineeringAsync();
        DeliverableKindForm off = new() { TeamId = Cast.ArtId, Id = figma, Name = "Figma file", IsOffered = false };
        await Cast.Lina.Teams.SaveDeliverableKindAsync(off, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => Expected(Cast.Mona).SaveAsync(Form(new ExpectedDeliverableForm { KindId = figma }), Ct));

        ExpectedDeliverableForm change = ExpectedDeliverableForm.From(Assert.Single((await ReadAsync(Cast.Rami)).Items), Cast.TaskId);
        change.Note = "Three sizes";
        await Expected(Cast.Rami).SaveAsync(change, Ct);

        ExpectedDeliverableView kept = Assert.Single((await ReadAsync(Cast.Omar)).Items);
        Assert.Equal((figma, "Figma file", "Three sizes", Cast.Huda.Id), (kept.Kind!.Id, kept.Kind.Name, kept.Note, kept.Approver!.Who.Id));
    }

    [Fact]
    public async Task The_assignee_hears_once_of_changes_others_make_until_they_read_of_them()
    {
        await SendToEngineeringAsync();
        await Expected(Cast.Mona).SaveAsync(Form("Hero"), Ct);
        await Expected(Cast.Rami).SaveAsync(Form("Logo"), Ct);

        InboxItemView told = Assert.Single(await ToldAsync(Cast.Omar));
        Assert.Equal((true, "\u2068Rami Aziz\u2069 changed what is expected of you on \u2068Sketch the hero\u2069"), (told.IsNew, told.Text));

        ExpectedDeliverableView hero = (await ReadAsync(Cast.Mona)).Items[0];
        await Cast.Workspace.Server.Api<IInboxService>(Cast.Omar.Browser).MarkSeenAsync(told.Id, Ct);
        await Expected(Cast.Mona).SaveAsync(ExpectedDeliverableForm.From(hero, Cast.TaskId), Ct);
        Assert.Equal([false], (await ToldAsync(Cast.Omar)).Select(item => item.IsNew));

        await Expected(Cast.Mona).RemoveAsync(new RemoveExpectedDeliverableForm(Cast.TaskId, hero.Id), Ct);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.Equal([false, true], await db.InboxItems.Where(item => item.RecipientId == Cast.Omar.Id && item.Kind == NoticeKind.ExpectedDeliverablesChanged).OrderBy(item => item.Id).Select(item => item.SeenAt == null).ToListAsync(Ct));
    }

    [Fact]
    public async Task An_assignee_who_asks_for_their_own_work_and_a_named_approver_hear_nothing()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Mona.Id);

        await Expected(Cast.Mona).SaveAsync(Form(new ExpectedDeliverableForm { Name = "Hero", Approver = ExpectedApprover.Person(Cast.Lina.Id) }), Ct);

        Assert.Equal((0, 0), (await Cast.Workspace.ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesChanged), await Cast.Workspace.ToldAsync(Cast.Lina, NoticeKind.ExpectedDeliverablesChanged)));
    }

    [Fact]
    public async Task The_history_names_what_was_added_changed_and_removed()
    {
        long link = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);
        await Expected(Cast.Mona).SaveAsync(Form(new ExpectedDeliverableForm { KindId = link }), Ct);
        ExpectedDeliverableForm change = ExpectedDeliverableForm.From((await ReadAsync(Cast.Mona)).Items[0], Cast.TaskId);
        change.Name = "Prototype";
        await Expected(Cast.Mona).SaveAsync(change, Ct);
        await Expected(Cast.Mona).RemoveAsync(new RemoveExpectedDeliverableForm(Cast.TaskId, change.Id!.Value), Ct);

        IReadOnlyList<ActivityView> history = (await Cast.Workspace.Server.Api<ITaskActivityService>(Cast.Huda.Browser).GetActivityAsync(new TaskActivityQuery { ItemId = Cast.TaskId, Mode = FeedMode.All }, Ct)).Items;

        Assert.Equal(
            [
                (ActivityKind.ExpectedDeliverableRemoved, null, "Prototype"), (ActivityKind.ExpectedDeliverableChanged, null, "Prototype"),
                (ActivityKind.ExpectedDeliverableAdded, nameof(DeliverableCarries.Link), null),
            ], history.Take(3).Select(entry => (entry.Kind, entry.From, entry.To)));
    }

    [Fact]
    public async Task Writers_pick_from_the_kinds_the_task_offers_and_from_approvers_by_the_rules_of_reviews()
    {
        await AddFigmaKindAsync();
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);

        ExpectedDeliverableOptions options = await Expected(Cast.Mona).GetOptionsAsync(Cast.TaskId, Ct);

        Assert.Equal([string.Empty, "Figma file"], options.Kinds.Select(kind => kind.Name));
        Assert.Equal(["Lina Haddad", "Mona Al-Saud"], options.Approvers.Select(person => person.Name));
        Assert.Contains("Engineering", options.Teams.Select(team => team.Name));
        ExpectedDeliverableOptions others = await Expected(Cast.Huda).GetOptionsAsync(Cast.TaskId, Ct);
        Assert.Equal((0, 0, 0), (others.Kinds.Count, others.Approvers.Count, others.Teams.Count));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewReviewerNotAllowed, () => Expected(Cast.Mona).SaveAsync(Form(new ExpectedDeliverableForm { Name = "Hero", Approver = ExpectedApprover.Person(Cast.Omar.Id) }), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => Expected(Cast.Mona).SaveAsync(Form(new ExpectedDeliverableForm { Name = "Hero", Approver = ExpectedApprover.Person(Cast.Huda.Id) }), Ct));
    }

    [Fact]
    public async Task A_team_named_to_approve_is_not_deleted()
    {
        long design = await Cast.Workspace.CreateTeamAsync("Design");
        ExpectedDeliverableForm form = Form("Hero");
        form.Approver = ExpectedApprover.Team(design);
        await Expected(Cast.Mona).SaveAsync(form, Ct);

        Assert.Equal(new ExpectedApproverView(ExpectedApprover.Team(design), "Design", null), Assert.Single((await ReadAsync(Cast.Mona)).Items).Approver);
        TeamRemovalRefusedException refused = await Assert.ThrowsAsync<TeamRemovalRefusedException>(() => Cast.Workspace.Server.Api<ITeamRemovalService>(Cast.Workspace.Admin.Browser).DeleteAsync(design, Ct));
        Assert.Equal((TeamHindranceKind.Reviews, 1), refused.Refusal.Hindrances.Select(hindrance => (hindrance.Kind, hindrance.Count)).Single());
    }

    private static IExpectedDeliverableService Expected(TestWorkspace.Member member) => member.Server.Api<IExpectedDeliverableService>(member.Browser);

    private ExpectedDeliverableForm Form(string name) => Form(new ExpectedDeliverableForm { Name = name });

    /// <summary><paramref name="form" /> about the cast's task.</summary>
    private ExpectedDeliverableForm Form(ExpectedDeliverableForm form)
    {
        form.TaskId = Cast.TaskId;
        return form;
    }

    private Task<Refusal?> OutcomeAsync(ExpectedDeliverableForm form) => TestWorkspace.OutcomeAsync(() => Expected(Cast.Mona).SaveAsync(form, Ct));

    /// <summary>The id of the person who last assigned the task with <paramref name="taskId" /> to somebody else; null for nobody.</summary>
    private async Task<long?> LastAssignerIdAsync(long taskId)
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return await db.Tasks.Where(item => item.Id == taskId).Select(item => item.LastAssignedById).SingleAsync(Ct);
    }

    private async Task<ExpectedDeliverablesView> ReadAsync(TestWorkspace.Member reader) => (await reader.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Expected;

    /// <summary>Fails unless <paramref name="writers" />, and none else of the cast, are shown that they may change the list and may.</summary>
    private async Task AssertWritersAsync(params TestWorkspace.Member[] writers)
    {
        foreach (TestWorkspace.Member member in new[] { Cast.Lina, Cast.Mona, Cast.Huda, Cast.Rami, Cast.Omar })
        {
            bool isWriter = writers.Any(writer => writer.Id == member.Id);
            Assert.Equal((member.Email, isWriter), (member.Email, (await ReadAsync(member)).CanChange));
            Assert.Equal(isWriter ? null : Refusal.ExpectedDeliverableChangeNotAllowed, await TestWorkspace.OutcomeAsync(() => Expected(member).RemoveAsync(new RemoveExpectedDeliverableForm(Cast.TaskId, TestWorkspace.UNKNOWN_ID), Ct)));
        }
    }

    /// <summary>Has Mona ask Engineering for the task and Rami give it to Omar.</summary>
    private async Task SendToEngineeringAsync()
    {
        await Cast.Mona.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);
        await Cast.Rami.AcceptAsync(Cast.TaskId, Cast.Omar.Id);
    }

    private async Task<long> AddFigmaKindAsync()
    {
        await Cast.Lina.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Name = "Figma file" }, Ct);
        return (await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind.Name == "Figma file").Id;
    }

    private async Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member) =>
        (await Cast.Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct)).Where(item => item.Kind == NoticeKind.ExpectedDeliverablesChanged).ToList();
}
