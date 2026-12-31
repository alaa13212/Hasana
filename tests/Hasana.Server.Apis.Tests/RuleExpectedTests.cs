using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a Rule adds to the Expected deliverables of the task that started it.</summary>
public sealed class RuleExpectedTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    private static RuleTriggerForm Started => RuleCast.Gets(WorkStatus.InProgress);

    [Fact]
    public async Task The_items_are_added_in_order_as_the_rule_says_and_the_assignee_is_told_once()
    {
        long link = await LinkKindAsync();
        await Rules.MakeAsync(("Ask", Started), RuleCast.Expect(
            new RuleExpectedForm { KindId = link, Name = "Hero", Note = "At full width", Approver = ExpectedApprover.Person(Cast.Sami.Id) },
            new RuleExpectedForm { KindId = link, Approver = ExpectedApprover.Team(Cast.StudioId) },
            new RuleExpectedForm { Name = "Copy", Approver = ExpectedApprover.ASKER },
            new RuleExpectedForm { Name = "Sizes" }));
        long task = await AddTaskAsync(Cast.Dina);

        await Rules.StartAsync(task);

        IReadOnlyList<ExpectedDeliverableView> items = await ItemsAsync(task);
        Assert.Equal(
        [
            new ExpectedDeliverableValues(link, "Hero", "At full width", ExpectedApprover.Person(Cast.Sami.Id)),
            new ExpectedDeliverableValues(link, string.Empty, string.Empty, ExpectedApprover.Team(Cast.StudioId)),
            new ExpectedDeliverableValues(null, "Copy", string.Empty, ExpectedApprover.ASKER),
            new ExpectedDeliverableValues(null, "Sizes", string.Empty, null),
        ], items.Select(item => item.Values));
        Assert.Equal(ExpectedApprover.Person(Cast.Mona.Id), items[2].ApproverNow!.Who);
        Assert.Equal(4, (await Rules.HistoryAsync(Cast.Mona, task)).Count(entry => entry.Kind == ActivityKind.ExpectedDeliverableAdded && entry.Actor.Kind == ActorKind.Rule));
        Assert.Single(await Rules.InboxAsync(Cast.Dina, task), item => item.Item.Kind == NoticeKind.ExpectedDeliverablesChanged);
    }

    [Fact]
    public async Task An_item_of_the_same_name_and_kind_already_there_is_skipped()
    {
        long link = await LinkKindAsync();
        long rule = await Rules.MakeAsync(("Ask", Started), RuleCast.Expect(
            new RuleExpectedForm { KindId = link, Name = "HERO" },
            new RuleExpectedForm { KindId = link },
            new RuleExpectedForm { Name = "Hero" },
            new RuleExpectedForm { Name = "hero", Note = "Twice in the Rule" },
            new RuleExpectedForm { Name = "Sizes" }));
        long task = await AddTaskAsync(Cast.Dina);
        await ExpectAsync(task, new ExpectedDeliverableForm { KindId = link, Name = "Hero" });
        await ExpectAsync(task, new ExpectedDeliverableForm { KindId = link });
        await ExpectAsync(task, new ExpectedDeliverableForm { Name = "Sizes" });
        ExpectedDeliverableView sizes = (await ItemsAsync(task))[^1];
        await Expected(Cast.Mona).MarkNotNeededAsync(new NotNeededForm { Expected = new ExpectedDeliverableKey(task, sizes.Id), Reason = "Known already" }, Ct);

        await Rules.StartAsync(task);

        Assert.Equal([(link, "Hero"), (link, ""), (null, "Sizes"), (null, "Hero")], (await ItemsAsync(task)).Select(item => (item.Kind?.Id, item.Name)));
        await AssertDoneAsync(rule, note: null);

        await Rules.StartAsync(task, WorkStatus.ToDo);
        await Rules.StartAsync(task);

        Assert.Equal(4, (await ItemsAsync(task)).Count);
        await AssertDoneAsync(rule, note: null);
    }

    [Fact]
    public async Task The_action_stops_at_20_with_a_note_on_the_run()
    {
        long rule = await Rules.MakeAsync(("Ask", Started), RuleCast.Expect(new RuleExpectedForm { Name = "Item 1" }, new RuleExpectedForm { Name = "Fits" }, new RuleExpectedForm { Name = "Too many" }));
        long task = await AddTaskAsync(Cast.Dina);
        for (int number = 1; number < ExpectedDeliverable.MAX_PER_TASK; number++)
            await ExpectAsync(task, new ExpectedDeliverableForm { Name = $"Item {number}" });

        await Rules.StartAsync(task);

        IReadOnlyList<ExpectedDeliverableView> items = await ItemsAsync(task);
        Assert.Equal((20, "Fits"), (items.Count, items[^1].Name));
        await AssertDoneAsync(rule, RuleRunNote.ExpectedLimitReached);

        await Rules.StartAsync(task, WorkStatus.ToDo);
        await Rules.StartAsync(task);

        Assert.Equal(20, (await ItemsAsync(task)).Count);
        await AssertDoneAsync(rule, RuleRunNote.ExpectedLimitReached);
    }

    [Fact]
    public async Task The_list_of_a_closed_task_stays_as_it_is()
    {
        long rule = await Rules.MakeAsync(("Ask", RuleCast.Completed), RuleCast.Expect(new RuleExpectedForm { Name = "Report" }));
        long task = await AddTaskAsync(Cast.Dina);

        await Rules.StartAsync(task, WorkStatus.Done);

        Assert.Empty(await ItemsAsync(task));
        Assert.Equal([Refusal.ClosedTaskExpectedNotChanged], await Rules.SkippedAsync(rule));
    }

    [Fact]
    public async Task A_rule_of_an_Intake_expects_what_its_team_offers()
    {
        long link = await LinkKindAsync();
        long rule = await Rules.MakeInIntakeAsync(("Ask", RuleCast.Lands()), RuleCast.Expect(new RuleExpectedForm { KindId = link, Name = "Hero", Approver = ExpectedApprover.Person(Cast.Sami.Id) }));

        long task = await Rules.LandAsync("Poster");
        await Rules.RunAsync();

        Assert.Equal(["Hero"], (await ItemsAsync(task)).Select(item => item.Name));
        RuleChoices choices = await Rules.Of(Cast.Dina).GetIntakeRuleChoicesAsync(Cast.ArtId, rule, Ct);
        Assert.Contains(choices.Expected.Kinds, kind => kind.Id == link);
        Assert.True(choices.Expected.CanNameAsker);
    }

    [Fact]
    public async Task A_rule_names_only_kinds_and_approvers_on_offer()
    {
        long other = await Cast.Workspace.KindIdAsync(await Cast.Workspace.CreateTeamAsync("Print"), DeliverableCarries.Link);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => MakeAsync(new RuleExpectedForm { KindId = other }));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewReviewerNotAllowed, () => MakeAsync(new RuleExpectedForm { Name = "Hero", Approver = ExpectedApprover.SOMEBODY }));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTemplateRole, () => MakeAsync(new RuleExpectedForm { Name = "Hero", Approver = ExpectedApprover.Role(1) }));
        await TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule, () => MakeAsync(new RuleExpectedForm { Note = "No name" }));
        await TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule, () => MakeAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule, () => MakeAsync(Enumerable.Range(1, 21).Select(number => new RuleExpectedForm { Name = $"Item {number}" }).ToArray()));
    }

    [Fact]
    public async Task What_the_rule_has_stays_when_it_is_offered_no_more()
    {
        long figma = await AddKindAsync(Cast.Sami, (Cast.ArtId, "Figma file"));
        long rule = await MakeAsync(new RuleExpectedForm { KindId = figma, Approver = ExpectedApprover.Person(Cast.Lina.Id) });
        await Cast.Sami.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Id = figma, Name = "Figma file", IsOffered = false }, Ct);

        RuleView saved = (await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules.Single(item => item.Id == rule);
        RuleForm form = RuleForm.From(saved, RuleHolder.OfProject(Cast.ProjectId));
        form.Actions[0].Expected[0].Note = "Three sizes";
        await Rules.MakeAsync(Cast.Mona, form);

        Assert.Equal(RuleHealth.Works, saved.Health);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => MakeAsync(new RuleExpectedForm { KindId = figma }));
        long task = await AddTaskAsync(Cast.Dina);
        await Rules.StartAsync(task);
        Assert.Equal((figma, "Three sizes"), (await ItemsAsync(task)).Select(item => (item.Kind!.Id, item.Note)).Single());
    }

    [Fact]
    public async Task A_kind_person_or_team_that_is_gone_is_a_fault_of_the_rule_and_the_action_is_skipped()
    {
        ITeamRemovalService removals = Cast.Workspace.Server.Api<ITeamRemovalService>(Cast.Workspace.Admin.Browser);
        long print = await Cast.Workspace.CreateTeamAsync("Print");
        await Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = print, PersonId = Cast.Lina.Id, Role = TeamRole.Lead }, Ct);
        long moved = await Cast.Lina.CreateProjectAsync("Posters", print);
        long proof = await AddKindAsync(Cast.Lina, (print, "Proof"));
        long ofKind = await Rules.MakeAsync(Cast.Lina, new RuleForm { Holder = RuleHolder.OfProject(moved), Name = "Of kind", Trigger = Started, Actions = [RuleCast.Expect(new RuleExpectedForm { KindId = proof })] });
        long ofPerson = await MakeAsync(new RuleExpectedForm { Name = "Hero", Approver = ExpectedApprover.Person(Cast.Dina.Id) });
        long design = await Cast.Workspace.CreateTeamAsync("Design");
        long ofTeam = await MakeAsync(new RuleExpectedForm { Name = "Copy", Approver = ExpectedApprover.Team(design) });
        await Cast.Lina.Projects.SetTeamAsync(new ProjectTeamForm { ProjectId = moved, TeamId = Cast.ArtId, Losses = new StandingLossAnswer() }, Ct);

        await removals.DeleteAsync(print, Ct);
        await removals.DeleteAsync(design, Ct);
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Dina.Id, Ct);
        await Rules.RunAsync();

        Assert.Equal((RuleThing.DeliverableKind, "Proof", RuleFaultReason.Removed), await FaultAsync(moved, ofKind));
        Assert.Equal((RuleThing.Person, "Dina Saleh", RuleFaultReason.Deactivated), await FaultAsync(Cast.ProjectId, ofPerson));
        Assert.Equal((RuleThing.Team, "Design", RuleFaultReason.Removed), await FaultAsync(Cast.ProjectId, ofTeam));
        long task = await AddTaskAsync(Cast.Sami);
        await Rules.StartAsync(task);
        Assert.Empty(await ItemsAsync(task));
        Assert.Equal([Refusal.UnknownPerson], await Rules.SkippedAsync(ofPerson));
        RuleForm tried = new()
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            Trigger = Started,
            Actions = [RuleCast.Expect(new RuleExpectedForm { Name = "Hero", Approver = ExpectedApprover.Person(Cast.Dina.Id) }), RuleCast.Expect(new RuleExpectedForm { Name = "Copy", Approver = ExpectedApprover.Team(design) }), RuleCast.Expect(new RuleExpectedForm { Name = "Hero" })],
        };
        RuleTrial trial = await Cast.Workspace.Server.Api<IRuleTrialService>(Cast.Lina.Browser).FindRouteAsync(new RuleTrialForm { TaskId = task, Rule = tried }, Ct);
        Assert.Equal([(Refusal.UnknownPerson, 0), (Refusal.UnknownTeam, 0), (null, 1)], trial.Additions.Select(addition => (addition.SkippedFor, addition.Added.Count)));

        async Task<(RuleThing, string?, RuleFaultReason)> FaultAsync(long projectId, long ruleId)
        {
            RuleView rule = (await Rules.Of(Cast.Lina).GetRulesAsync(projectId, Ct)).Rules.Single(item => item.Id == ruleId);
            Assert.Equal(RuleHealth.SkipsActions, rule.Health);
            RuleFault fault = Assert.Single(rule.Faults);
            return (fault.Part.Thing, fault.Name, fault.Reason);
        }
    }

    [Fact]
    public async Task Trying_the_rule_tells_what_each_action_would_add_to_the_task()
    {
        long link = await LinkKindAsync();
        long task = await AddTaskAsync(Cast.Dina);
        await ExpectAsync(task, new ExpectedDeliverableForm { Name = "Copy" });
        RuleForm form = new()
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            Trigger = Started,
            Actions = [RuleCast.Say("Hello"), RuleCast.Expect(new RuleExpectedForm { Name = "Copy" }, new RuleExpectedForm { KindId = link }, new RuleExpectedForm { Name = "Hero" }), RuleCast.Expect(new RuleExpectedForm { Name = "Hero" })],
            Branches = [BranchCast.Named("Banner", RuleCast.Expect(new RuleExpectedForm { Name = "Wide" })), BranchCast.Otherwise(RuleCast.Expect(new RuleExpectedForm { Name = "Tall" }))],
        };

        IReadOnlyList<RuleTrialAddition> additions = await TryAsync();

        Assert.Equal([(2, 2), (3, 0), (5, 1)], additions.Select(addition => (addition.Position, addition.Added.Count)));
        Assert.Equal([new ExpectedDeliverableName(null, DeliverableCarries.Link), new ExpectedDeliverableName("Hero", null)], additions[0].Added);
        Assert.Equal("Tall", additions[2].Added[0].Name);
        Assert.Single(await ItemsAsync(task));

        for (int number = 1; number < ExpectedDeliverable.MAX_PER_TASK - 1; number++)
            await ExpectAsync(task, new ExpectedDeliverableForm { Name = $"Item {number}" });

        Assert.Equal([(1, true), (0, true), (0, true)], (await TryAsync()).Select(addition => (addition.Added.Count, addition.HasLeftOut)));
        await Rules.StartAsync(task, WorkStatus.Done);
        Assert.All(await TryAsync(), addition => Assert.Equal((Refusal.ClosedTaskExpectedNotChanged, 0), (addition.SkippedFor, addition.Added.Count)));

        async Task<IReadOnlyList<RuleTrialAddition>> TryAsync() =>
            (await Cast.Workspace.Server.Api<IRuleTrialService>(Cast.Mona.Browser).FindRouteAsync(new RuleTrialForm { TaskId = task, Rule = form }, Ct)).Additions;
    }

    private static IExpectedDeliverableService Expected(TestWorkspace.Member member) => member.Server.Api<IExpectedDeliverableService>(member.Browser);

    private Task<long> MakeAsync(params RuleExpectedForm[] items) => Rules.MakeAsync(("Ask", Started), RuleCast.Expect(items));

    private Task<long> LinkKindAsync() => Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);

    private async Task<long> AddKindAsync(TestWorkspace.Member lead, (long TeamId, string Name) kind)
    {
        await lead.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = kind.TeamId, Name = kind.Name }, Ct);
        return (await lead.Teams.GetPoliciesAsync(kind.TeamId, Ct)).DeliverableKinds.Single(saved => saved.Name == kind.Name).Id;
    }

    /// <summary>Has Mona add a task for <paramref name="assignee" />.</summary>
    private async Task<long> AddTaskAsync(TestWorkspace.Member assignee)
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        await Cast.Mona.AssignAsync(task, assignee.Id);
        return task;
    }

    private async Task ExpectAsync(long task, ExpectedDeliverableForm form)
    {
        form.TaskId = task;
        await Expected(Cast.Mona).SaveAsync(form, Ct);
    }

    private async Task<IReadOnlyList<ExpectedDeliverableView>> ItemsAsync(long task) => (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Expected.Items;

    /// <summary>Checks that the newest run of the Rule did its one action, and what it notes on it.</summary>
    private async Task AssertDoneAsync(long rule, RuleRunNote? note)
    {
        RuleRunActionView action = Assert.Single((await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = rule }, Ct)).Runs[0].Actions);
        Assert.Equal((false, note), (action.IsSkipped, action.Note));
    }
}
