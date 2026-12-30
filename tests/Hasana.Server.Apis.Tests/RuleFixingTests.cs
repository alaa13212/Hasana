using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Jobs;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Comments;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a Rule does, and says of itself, while something it names is gone, and whom it is told to.</summary>
public sealed class RuleFixingTests(PostgresContainer postgres) : RuleFixingTestsBase(postgres)
{
    [Fact]
    public async Task A_removed_section_skips_the_action_that_moves_there_and_stops_the_rule_that_waits_for_it()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long skipping = await Rules.MakeAsync(("Skips", RuleCast.Added), RuleCast.MoveTo(doing), RuleCast.Set(WorkStatus.InProgress));
        long stopped = await Rules.MakeAsync(("Stops", RuleCast.MovedTo(doing)), RuleCast.Set(WorkStatus.Done));
        await RemoveSectionAsync(doing);

        await AddAsync("Sketch");

        Assert.Equal([Refusal.UnknownSection, null], await Rules.SkippedAsync(skipping));
        (RuleView skips, RuleView stops) = (await ReadAsync(skipping), await ReadAsync(stopped));
        Assert.Equal([Fault(RuleStepKind.Action, 1).About(RuleThing.Section, doing)], skips.Faults.Select(fault => fault.Part));
        Assert.Equal([Fault(RuleStepKind.Trigger).About(RuleThing.Section, doing)], stops.Faults.Select(fault => fault.Part));
        Assert.Equal(["Doing", "Doing"], skips.Faults.Concat(stops.Faults).Select(fault => fault.Name));
        Assert.Equal((RuleHealth.SkipsActions, RuleHealth.Stops, true), (skips.Health, stops.Health, stops.IsOn));
    }

    [Fact]
    public async Task Nobody_is_told_of_a_removed_section_that_is_put_back_and_no_rule_acts_on_it_meanwhile()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long sketch = await Cast.Mona.QuickAddAsync(new QuickAddForm { ProjectId = Cast.ProjectId, SectionId = doing, Name = "Sketch" });
        long onMove = await Rules.MakeAsync(("On move", RuleCast.MovedTo(doing)), RuleCast.Set(WorkStatus.Done));
        long moving = await Rules.MakeAsync(("Sort", RuleCast.Added), RuleCast.MoveTo(doing));
        RuleForm asking = FormOf(("Elsewhere", RuleCast.Added), RuleCast.Set(WorkStatus.Done));
        asking.Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Section, Operator = FilterOperator.IsNot, Values = [$"{doing}"] }] };
        await Rules.MakeAsync(Cast.Mona, asking);

        await RemoveSectionAsync(doing);
        long ink = await AddAsync("Ink");
        Assert.Equal((WorkStatus.ToDo, null), await Rules.OutcomeAsync(ink));
        Assert.Equal([Refusal.UnknownSection], await Rules.SkippedAsync(moving));
        Assert.Equal((RuleHealth.Stops, "Doing"), ((await ReadAsync(onMove)).Health, Assert.Single((await ReadAsync(onMove)).Faults).Name));
        await RestoreSectionAsync(doing);

        Assert.Equal((WorkStatus.ToDo, "Doing"), await Rules.OutcomeAsync(sketch));
        Assert.Equal((RuleHealth.Works, 0), ((await ReadAsync(onMove)).Health, (await ReadAsync(onMove)).Faults.Count));
        await ExpireAsync<RemovedSectionExpiry>();
        Assert.Equal((0, 0), await ToldAsync(Cast.Sami));
        Assert.Equal((0, 0), await ToldAsync(Cast.Dina));
    }

    [Fact]
    public async Task A_section_removed_again_after_an_undo_is_told_of_once_when_it_can_no_longer_be_put_back()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long rule = await Rules.MakeAsync(("On move", RuleCast.MovedTo(doing)), RuleCast.Set(WorkStatus.Done));
        await RemoveSectionAsync(doing);
        await Rules.RunAsync();
        await RestoreSectionAsync(doing);
        await RemoveSectionAsync(doing);
        Assert.Equal((0, 0), await ToldAsync(Cast.Sami));

        await ExpireAsync<RemovedSectionExpiry>();

        Assert.Equal((0, 1), await ToldAsync(Cast.Sami));
        Assert.Equal((0, 1), await ToldAsync(Cast.Dina));
        Assert.Equal("Doing", Assert.Single((await ReadAsync(rule)).Faults).Name);
        await AddAsync("Sketch");
        Assert.Equal((0, 1), await ToldAsync(Cast.Sami));
    }

    [Fact]
    public async Task The_lead_and_Dispatchers_are_told_once_and_again_only_when_a_rule_that_skipped_stops()
    {
        long[] sections = [await Rules.AddSectionAsync("Doing"), await Rules.AddSectionAsync("Later"), await Rules.AddSectionAsync("Start")];
        long rule = await Rules.MakeAsync(Cast.Dina, FormOf(("Sort", RuleCast.MovedTo(sections[2])), RuleCast.MoveTo(sections[0]), RuleCast.MoveTo(sections[1])));

        await RemoveSectionForGoodAsync(sections[0]);
        Assert.Equal((1, 0), await ToldAsync(Cast.Sami));
        InboxItemView told = Assert.Single(await Cast.Workspace.Server.Api<IInboxService>(Cast.Sami.Browser).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.RuleSkipsAction);
        Assert.Equal(("The rule \u2068Sort\u2069 on \u2068Spring release\u2069 needs fixing: it skips an action, because something the action needs is gone", Cast.ProjectId, rule, ActorKind.Hasana),
            (told.Text, told.ProjectId, told.AboutRuleId, told.Actor.Kind));

        await RemoveSectionForGoodAsync(sections[1]);
        Assert.Equal((1, 0), await ToldAsync(Cast.Sami));
        Assert.Equal(2, (await ReadAsync(rule)).Faults.Count);

        await RemoveSectionForGoodAsync(sections[2]);
        Assert.Equal((0, 1), await ToldAsync(Cast.Sami));
        Assert.Equal((0, 1), await ToldAsync(Cast.Dina));
        Assert.Equal((0, 0), await ToldAsync(Cast.Mona));
        Assert.Equal((0, 0), await ToldAsync(Cast.Lina));
    }

    [Fact]
    public async Task A_rule_that_is_fixed_and_saved_runs_again_and_is_told_of_again_when_it_breaks_anew()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long later = await Rules.AddSectionAsync("Later");
        long rule = await Rules.MakeAsync(("Sort", RuleCast.Added), RuleCast.MoveTo(doing));
        await RemoveSectionForGoodAsync(doing);
        Assert.Equal((1, 0), await ToldAsync(Cast.Sami));
        Assert.Equal([(true, false)], await SkippingNewsAsync());

        RuleForm form = RuleForm.From(await ReadAsync(rule), RuleHolder.OfProject(Cast.ProjectId));
        form.Name = "Renamed";
        await Rules.MakeAsync(Cast.Mona, form);
        Assert.Equal(RuleHealth.SkipsActions, (await ReadAsync(rule)).Health);
        Assert.Equal([(true, false)], await SkippingNewsAsync());

        form = RuleForm.From(await ReadAsync(rule), RuleHolder.OfProject(Cast.ProjectId));
        form.Actions = [RuleCast.MoveTo(later)];
        await Rules.MakeAsync(Cast.Mona, form);
        Assert.Equal([(false, true)], await SkippingNewsAsync());
        await AddAsync("Sketch");
        Assert.Equal([null], await Rules.SkippedAsync(rule));
        Assert.Empty((await ReadAsync(rule)).Faults);

        await RemoveSectionForGoodAsync(later);
        Assert.Equal((1, 0), await ToldAsync(Cast.Sami));
        Assert.Equal([(true, false)], await SkippingNewsAsync());

        async Task<IEnumerable<(bool IsNew, bool IsSettled)>> SkippingNewsAsync() => (await Cast.Workspace.Server.Api<IInboxService>(Cast.Sami.Browser).GetItemsAsync(InboxQueue.Activity, Ct))
            .Where(item => item.Kind == NoticeKind.RuleSkipsAction).Select(item => (item.IsNew, item.Standing.IsSettled));
    }

    [Fact]
    public async Task What_told_of_a_broken_rule_is_dealt_with_once_the_rule_is_removed()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long rule = await Rules.MakeAsync(("On move", RuleCast.MovedTo(doing)), RuleCast.Set(WorkStatus.Done));
        await RemoveSectionForGoodAsync(doing);
        Assert.Equal((0, 1), await ToldAsync(Cast.Sami));

        await Rules.Of(Cast.Mona).DeleteRuleAsync(rule, Ct);

        InboxItemView told = Assert.Single(await Cast.Workspace.Server.Api<IInboxService>(Cast.Sami.Browser).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.RuleStopped);
        Assert.Equal((false, true), (told.IsNew, told.Standing.IsSettled));
    }

    [Fact]
    public async Task The_nearest_lead_above_is_told_when_the_team_has_neither_lead_nor_Dispatcher()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        await Rules.MakeAsync(("Sort", RuleCast.MovedTo(doing)), RuleCast.Set(WorkStatus.Done));
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
            await db.TeamMemberships.Where(membership => membership.TeamId == Cast.ArtId && membership.Role != TeamRole.Member).ExecuteDeleteAsync(Ct);

        await RemoveSectionForGoodAsync(doing);

        Assert.Equal((0, 1), await ToldAsync(Cast.Lina));
    }

    [Fact]
    public async Task A_rule_that_is_switched_off_is_told_of_once_it_is_switched_on()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long rule = await Rules.MakeAsync(("Sort", RuleCast.Added), RuleCast.MoveTo(doing));
        await Rules.Of(Cast.Mona).SetOnAsync(new RuleSwitchForm { RuleId = rule, IsOn = false }, Ct);

        await RemoveSectionForGoodAsync(doing);
        Assert.Equal((0, 0), await ToldAsync(Cast.Sami));
        Assert.Equal(RuleHealth.SkipsActions, (await ReadAsync(rule)).Health);

        await Rules.Of(Cast.Mona).SetOnAsync(new RuleSwitchForm { RuleId = rule, IsOn = true }, Ct);
        Assert.Equal((1, 0), await ToldAsync(Cast.Sami));
    }

    [Fact]
    public async Task Someone_who_leaves_the_team_breaks_only_the_actions_that_assign_them_there_until_they_return()
    {
        long assigning = await Rules.MakeAsync(("Assign", RuleCast.Added), RuleCast.AssignTo(Cast.Dina), RuleCast.Set(WorkStatus.InProgress));
        long splitting = await Rules.MakeAsync(("Split", RuleCast.Added), RuleCast.AddSubtasks(new RuleNewTaskForm { Name = "Test", PersonId = Cast.Dina.Id }));
        long following = await Rules.MakeAsync(("Follow", RuleCast.Added), RuleCast.Follow(RuleRoles.None, Cast.Dina), RuleCast.Say($"[]({new MentionLink(MentionKind.Person, Cast.Dina.Id).ToAddress()})"));
        long waiting = await Rules.MakeAsync(("Wait", AssignedTo(Cast.Dina)), RuleCast.Set(WorkStatus.Done));
        await SeatAsync(Cast.Dina, Cast.StudioId);
        ITeamService teams = Cast.Workspace.Server.Api<ITeamService>(Cast.Workspace.Admin.Browser);
        await teams.RemoveMemberAsync(Cast.ArtId, Cast.Dina.Id, Ct);

        await AddAsync("Sketch");

        Assert.Equal([Refusal.AssigneeNotInTeam, null], await Rules.SkippedAsync(assigning));
        Assert.Equal([Refusal.AssigneeNotInTeam], await Rules.SkippedAsync(splitting));
        Assert.Equal([null, null], await Rules.SkippedAsync(following));
        RuleFault fault = Assert.Single((await ReadAsync(assigning)).Faults);
        Assert.Equal((RuleFaultReason.LeftTeam, "Dina Saleh"), (fault.Reason, fault.Name));
        Assert.Equal((RuleHealth.Works, RuleHealth.Works), ((await ReadAsync(following)).Health, (await ReadAsync(waiting)).Health));
        Assert.Equal((2, 0), await ToldAsync(Cast.Sami));

        await SeatAsync(Cast.Dina, Cast.ArtId);
        await AddAsync("Ink");
        Assert.Equal([null, null], await Rules.SkippedAsync(assigning));
        Assert.Empty((await ReadAsync(assigning)).Faults);
        Assert.Equal((0, 0), await NewsAsync(Cast.Sami));
        await teams.RemoveMemberAsync(Cast.ArtId, Cast.Dina.Id, Ct);
        Assert.Equal(((2, 0), (2, 0)), (await ToldAsync(Cast.Sami), await NewsAsync(Cast.Sami)));
    }

    [Fact]
    public async Task Someone_deactivated_breaks_what_assigns_mentions_or_adds_them_and_stops_a_rule_whose_trigger_or_condition_names_them()
    {
        string mention = $"[]({new MentionLink(MentionKind.Person, Cast.Omar.Id).ToAddress()})";
        long acting = await Rules.MakeAsync(("Act", RuleCast.Added), RuleCast.Say(mention), RuleCast.Follow(RuleRoles.None, Cast.Omar, Cast.Lina), RuleCast.Set(WorkStatus.InProgress));
        long waiting = await Rules.MakeAsync(("Wait", AssignedTo(Cast.Omar)), RuleCast.Set(WorkStatus.Done));
        RuleForm asking = FormOf(("Ask", RuleCast.Added), RuleCast.Set(WorkStatus.Done));
        asking.Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.IsNot, Values = [$"{Cast.Omar.Id}"] }] };
        asking.RuleId = await Rules.MakeAsync(Cast.Mona, asking);
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Omar.Id, Ct);

        long task = await AddAsync("Sketch");

        Assert.Equal([Refusal.UnknownPerson, Refusal.UnknownPerson, null], await Rules.SkippedAsync(acting));
        Assert.Equal(WorkStatus.InProgress, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Status);
        Assert.Equal((RuleHealth.Stops, RuleHealth.Stops), ((await ReadAsync(waiting)).Health, (await ReadAsync(asking.RuleId.Value)).Health));
        Assert.All((await ReadAsync(acting)).Faults, fault => Assert.Equal((RuleFaultReason.Deactivated, "Omar Haddad"), (fault.Reason, fault.Name)));
        Assert.Equal((1, 2), await ToldAsync(Cast.Sami));

        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
            await db.People.Where(person => person.Id == Cast.Omar.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, (DateTimeOffset?)null), Ct);

        Assert.Empty((await ReadAsync(acting)).Faults);
        await AddAsync("Ink");
        Assert.Equal([null, null, null], await Rules.SkippedAsync(acting));
    }

    [Fact]
    public async Task A_deleted_project_is_named_to_those_who_could_read_it_and_the_mark_ends_when_it_is_restored()
    {
        long archive = await Cast.Mona.CreateProjectAsync("Secret archive", (Cast.ArtId, ItemVisibility.Private));
        long rule = await Rules.MakeAsync(("Hand over", RuleCast.Added), RuleCast.AddTo(archive));
        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Sami.Browser).DeleteProjectAsync(archive, Ct);

        await AddAsync("Sketch");

        Assert.Equal([Refusal.UnknownProject], await Rules.SkippedAsync(rule));
        Assert.Equal((1, 0), await ToldAsync(Cast.Sami));
        Assert.Equal("Secret archive", Assert.Single((await ReadAsync(rule)).Faults).Name);
        Assert.Null(Assert.Single(Assert.Single((await Rules.Of(Cast.Omar).GetRulesAsync(Cast.ProjectId, Ct)).Rules).Faults).Name);

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = archive }, Ct);

        Assert.Empty((await ReadAsync(rule)).Faults);
        await AddAsync("Ink");
        Assert.Equal([null], await Rules.SkippedAsync(rule));
        Assert.Equal(2, (await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = rule }, Ct)).Runs.Count);
    }

    [Fact]
    public async Task A_field_and_a_tag_that_are_gone_are_named_as_they_were_and_end_the_mark_when_they_return()
    {
        long notes = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        await Cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = Cast.ProjectId, Name = "Urgent" }, Ct);
        long urgent = Assert.Single((await Rules.Of(Cast.Mona).GetRuleChoicesAsync(Cast.ProjectId, null, Ct)).Tags).Id;
        long rule = await Rules.MakeAsync(("Fill", RuleCast.Added), RuleCast.AnswerField(notes, "Hello"), RuleCast.AddTag(urgent));

        await Cast.Mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = notes }, Ct);
        await Cast.Mona.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = Cast.ProjectId, TagId = urgent }, Ct);
        await AddAsync("Sketch");

        Assert.Equal([Refusal.UnknownField, Refusal.UnknownTag], await Rules.SkippedAsync(rule));
        Assert.Equal(["Notes", "Urgent"], (await ReadAsync(rule)).Faults.Select(fault => fault.Name));
        Assert.Equal((1, 0), await ToldAsync(Cast.Sami));

        await Cast.Mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = notes, IsListed = true }, Ct);
        Assert.Equal(["Urgent"], (await ReadAsync(rule)).Faults.Select(fault => fault.Name));
    }

    [Fact]
    public async Task A_field_that_leaves_the_list_and_returns_settles_what_was_told_and_is_told_of_anew_in_its_place()
    {
        long notes = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        await Rules.MakeAsync(("Fill", RuleCast.Added), RuleCast.AnswerField(notes, "Hello"));
        await Rules.MakeAsync(("Also", RuleCast.Added), RuleCast.AnswerField(notes, "Hi"));

        await ListAsync(false);
        Assert.Equal([(true, false), (true, false)], await NewsAsync());

        await ListAsync(true);
        Assert.Equal([(false, true), (false, true)], await NewsAsync());

        await ListAsync(false);
        Assert.Equal([(true, false), (true, false)], await NewsAsync());

        async Task ListAsync(bool isListed)
        {
            await Cast.Mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = notes, IsListed = isListed }, Ct);
            await Rules.RunAsync();
        }

        async Task<IEnumerable<(bool IsNew, bool IsSettled)>> NewsAsync() => (await Cast.Workspace.Server.Api<IInboxService>(Cast.Sami.Browser).GetItemsAsync(InboxQueue.Activity, Ct))
            .Where(item => item.Kind == NoticeKind.RuleSkipsAction).Select(item => (item.IsNew, item.Standing.IsSettled));
    }

    [Fact]
    public async Task A_task_a_condition_names_stops_the_rule_while_it_is_deleted()
    {
        long campaign = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Campaign");
        long rule = await Rules.MakeAsync(Cast.Mona, About(campaign));

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Sami.Browser).DeleteTaskAsync(campaign, Ct);

        Assert.Equal((0, 1), await ToldAsync(Cast.Sami));
        RuleFault fault = Assert.Single((await ReadAsync(rule)).Faults);
        Assert.Equal((RuleStepKind.Conditions, "Campaign"), (fault.Part.Step, fault.Name));

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = campaign }, Ct);
        await Rules.RunAsync();
        Assert.Empty((await ReadAsync(rule)).Faults);
    }

    [Fact]
    public async Task Removing_a_section_field_or_tag_names_each_rule_and_whether_it_stops_and_counts_those_the_person_may_not_read()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long notes = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        await Cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = Cast.ProjectId, Name = "Urgent" }, Ct);
        long urgent = Assert.Single((await Rules.Of(Cast.Mona).GetRuleChoicesAsync(Cast.ProjectId, null, Ct)).Tags).Id;
        long skips = await Rules.MakeAsync(("Skips", RuleCast.Added), RuleCast.MoveTo(doing), RuleCast.AnswerField(notes, "Hello"));
        long stops = await Rules.MakeAsync(("Stops", RuleCast.MovedTo(doing)), RuleCast.MoveTo(doing), RuleCast.AddTag(urgent));
        long secret = await Cast.Sami.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        RuleForm hidden = FormOf(("Hand over", RuleCast.Added), RuleCast.AddTo(Cast.ProjectId, doing));
        hidden.Holder = RuleHolder.OfProject(secret);
        await Rules.MakeAsync(Cast.Sami, hidden);
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
            await db.Projects.Where(project => project.Id == secret).ExecuteUpdateAsync(setters => setters.SetProperty(project => project.TeamId, Cast.StudioId), Ct);


        RulesAndFormsInUse sections = await UsersOfAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Section, doing).In(Cast.ProjectId));
        Assert.Equal([(skips, "Skips", "Spring release", false), (stops, "Stops", "Spring release", true)], sections.Rules.Select(rule => (rule.Id, rule.Name, rule.HolderName, rule.HasToStop)));
        Assert.Equal((0, 1), (sections.MoreCount, sections.HiddenCount));
        Assert.Equal([skips], (await UsersOfAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Field, notes).In(Cast.ProjectId))).Rules.Select(rule => rule.Id));
        Assert.Equal([stops], (await UsersOfAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Tag, urgent).In(Cast.ProjectId))).Rules.Select(rule => rule.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => UsersOfAsync(Cast.Omar, RuleUseQuery.Of(RuleThing.Section, doing).In(Cast.ProjectId)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => UsersOfAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Section, doing).In(secret)));
        Assert.False((await UsersOfAsync(Cast.Lina, RuleUseQuery.Of(RuleThing.Section, doing).In(secret))).HasAny);
    }

    [Fact]
    public async Task Someone_about_to_leave_a_team_or_be_deactivated_names_the_rules_that_need_them()
    {
        long assigns = await Rules.MakeAsync(("Assigns", RuleCast.Added), RuleCast.AssignTo(Cast.Dina));
        long follows = await Rules.MakeAsync(("Follows", RuleCast.Added), RuleCast.Follow(RuleRoles.None, Cast.Dina));
        long waits = await Rules.MakeAsync(("Waits", AssignedTo(Cast.Dina)), RuleCast.Set(WorkStatus.Done));
        await SeatAsync(Cast.Dina, Cast.StudioId);

        Assert.Equal([(assigns, false)], await StoppingAsync(Cast.Sami, RuleUseQuery.Leaving(Cast.ArtId, Cast.Dina.Id)));
        Assert.Empty(await StoppingAsync(Cast.Lina, RuleUseQuery.Leaving(Cast.StudioId, Cast.Dina.Id)));
        Assert.Equal([(assigns, false), (follows, false), (waits, true)], await StoppingAsync(Cast.Workspace.Admin, RuleUseQuery.Of(RuleThing.Person, Cast.Dina.Id)));
        await TestWorkspace.AssertRefusedAsync(Refusal.MembershipChangeNotAllowed, () => UsersOfAsync(Cast.Mona, RuleUseQuery.Leaving(Cast.ArtId, Cast.Dina.Id)));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => UsersOfAsync(Cast.Sami, RuleUseQuery.Of(RuleThing.Person, Cast.Dina.Id)));
    }

    [Fact]
    public async Task Deleting_a_project_or_task_names_the_rules_elsewhere_that_need_it()
    {
        long archive = await Cast.Mona.CreateProjectAsync("Archive", Cast.ArtId);
        long handing = await Rules.MakeAsync(("Hand over", RuleCast.Added), RuleCast.AddTo(archive));
        long campaign = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Campaign");
        long relating = await Rules.MakeAsync(Cast.Mona, About(campaign));

        Assert.Equal([(handing, false)], await StoppingAsync(Cast.Sami, RuleUseQuery.Of(RuleThing.Project, archive)));
        Assert.Empty(await StoppingAsync(Cast.Sami, RuleUseQuery.Of(RuleThing.Project, Cast.ProjectId)));
        Assert.Equal([(relating, true)], await StoppingAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Task, campaign)));
        long parent = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Season");
        long child = await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Teaser" }, Ct);
        long naming = await Rules.MakeAsync(Cast.Mona, About(await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Storyboard" }, Ct)));
        Assert.Equal([(naming, true)], await StoppingAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Task, parent)));
        Assert.Equal([(naming, true)], await StoppingAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Task, child, parent)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectDeleteNotAllowed, () => UsersOfAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Project, archive)));
    }

    [Fact]
    public async Task Checks_that_run_together_tell_of_a_break_once()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long rule = await Rules.MakeAsync(("Sort", RuleCast.Added), RuleCast.MoveTo(doing));
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
            await db.Sections.Where(section => section.Id == doing).ExecuteDeleteAsync(Ct);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            await using AsyncServiceScope scope = Cast.Workspace.Server.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IJobHandler<CheckRules>>().HandleAsync(new CheckRules([rule]), Ct);
        }));

        Assert.Equal((1, 0), await ToldAsync(Cast.Sami));
    }

    private Task RestoreSectionAsync(long sectionId) => Cast.Mona.Projects.RestoreSectionAsync(new RemoveSectionForm { OwnerId = Cast.ProjectId, SectionId = sectionId }, Ct);

    private static RulePart Fault(RuleStepKind step, int? actionPosition = null) => RulePart.Of(step, actionPosition);

    private static RuleTriggerForm AssignedTo(TestWorkspace.Member member) => new() { Kind = RuleTriggerKind.AssignedToPerson, Choice = RuleTriggerChoice.Chosen, PersonId = member.Id };
}
