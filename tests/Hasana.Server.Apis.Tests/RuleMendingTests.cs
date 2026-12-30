using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>How the mark on a Rule comes and ends as what it names moves, is purged, comes back or is chosen again.</summary>
public sealed class RuleMendingTests(PostgresContainer postgres) : RuleFixingTestsBase(postgres)
{
    private IDeletionService AdminDeletions => Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser);

    private ITeamService TeamsAsAdmin => Cast.Workspace.Server.Api<ITeamService>(Cast.Workspace.Admin.Browser);

    [Fact]
    public async Task A_task_a_condition_names_stops_the_rule_each_time_it_moves_to_another_project()
    {
        long campaign = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Campaign");
        long elsewhere = await Cast.Mona.CreateProjectAsync("Elsewhere", Cast.ArtId);
        long rule = await Rules.MakeAsync(Cast.Mona, About(campaign));

        await MoveAsync(campaign, (Cast.ProjectId, elsewhere));
        Assert.Equal((0, 1), await ToldAsync(Cast.Sami));
        Assert.Equal((RuleHealth.Stops, "Campaign"), ((await ReadAsync(rule)).Health, Assert.Single((await ReadAsync(rule)).Faults).Name));
        await CheckAsync(rule);
        Assert.Equal((0, 1), await ToldAsync(Cast.Sami));

        await MoveAsync(campaign, (elsewhere, Cast.ProjectId));
        Assert.Equal(((0, 1), (0, 0)), (await ToldAsync(Cast.Sami), await NewsAsync(Cast.Sami)));
        Assert.Empty((await ReadAsync(rule)).Faults);

        await MoveAsync(campaign, (Cast.ProjectId, elsewhere));
        Assert.Equal(((0, 1), (0, 1)), (await ToldAsync(Cast.Sami), await NewsAsync(Cast.Sami)));
    }

    [Fact]
    public async Task A_restored_project_that_takes_its_task_back_stops_the_rule_that_names_it_elsewhere()
    {
        long origin = await Cast.Mona.CreateProjectAsync("Origin", Cast.ArtId);
        long campaign = await Cast.Mona.QuickAddAsync(origin, "Campaign");
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = campaign, ProjectId = Cast.ProjectId }, Ct);
        await AdminDeletions.DeleteProjectAsync(origin, Ct);
        long rule = await Rules.MakeAsync(Cast.Mona, About(campaign));
        Assert.Equal((0, 0), await ToldAsync(Cast.Sami));
        Assert.Empty((await ReadAsync(rule)).Faults);

        await AdminDeletions.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = origin }, Ct);

        Assert.Equal((0, 1), await ToldAsync(Cast.Sami));
        Assert.Equal(RuleHealth.Stops, (await ReadAsync(rule)).Health);
    }

    [Fact]
    public async Task A_purged_project_and_task_keep_their_names_for_those_who_could_read_them()
    {
        long archive = await Cast.Mona.CreateProjectAsync("Secret archive", (Cast.ArtId, ItemVisibility.Private));
        long open = await Cast.Mona.CreateProjectAsync("Open archive", Cast.ArtId);
        long guarded = await Cast.Mona.CreateProjectAsync("Guarded archive", (Cast.ArtId, ItemVisibility.Private));
        await Cast.Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = guarded, PersonId = Cast.Omar.Id }, Ct);
        long campaign = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Campaign");
        long moved = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Moved");
        long unnamed = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Unnamed");
        long handing = await Rules.MakeAsync(("Hand over", RuleCast.Added), RuleCast.AddTo(archive), RuleCast.AddTo(open), RuleCast.AddTo(guarded));
        long relating = await Rules.MakeAsync(Cast.Mona, About(campaign));
        long following = await Rules.MakeAsync(Cast.Mona, About(moved));
        await MoveAsync(moved, (Cast.ProjectId, archive));

        await PurgeAsync(DeletedKind.Project, archive, open, guarded);
        await PurgeAsync(DeletedKind.Task, campaign, unnamed);

        Assert.Equal(["Secret archive", "Open archive", "Guarded archive"], await NamesAsync(Cast.Mona, handing));
        Assert.Equal([null, "Open archive", "Guarded archive"], await NamesAsync(Cast.Omar, handing));
        Assert.Equal(["Campaign"], await NamesAsync(Cast.Omar, relating));
        Assert.Equal(["Moved"], await NamesAsync(Cast.Mona, following));
        Assert.Equal([null], await NamesAsync(Cast.Omar, following));
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.False(await db.RuleGoneNames.AnyAsync(name => name.ThingId == unnamed && name.Thing == RuleThing.Task, Ct));
    }

    [Fact]
    public async Task Only_what_a_rule_that_stays_names_keeps_its_name()
    {
        long own = await Cast.Mona.CreateProjectAsync("Own", Cast.ArtId);
        long campaign = await Cast.Mona.QuickAddAsync(own, "Campaign");
        RuleForm about = About(campaign);
        about.Holder = RuleHolder.OfProject(own);
        await Rules.MakeAsync(Cast.Mona, about);
        await RemoveSectionAsync(await Rules.AddSectionAsync("Doing"));

        await PurgeAsync(DeletedKind.Project, own);

        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.Empty(await db.RuleGoneNames.Where(name => name.ProjectId == own || name.ProjectId == Cast.ProjectId).ToListAsync(Ct));
        Assert.Empty(await db.RuleGoneProjects.Where(project => project.ProjectId == own).ToListAsync(Ct));
    }

    [Fact]
    public async Task An_assignee_who_changed_teams_is_assigned_in_their_new_team_only_once_chosen_again()
    {
        long rule = await Rules.MakeAsync(("Assign", RuleCast.Added), RuleCast.AssignTo(Cast.Dina));
        await TeamsAsAdmin.RemoveMemberAsync(Cast.ArtId, Cast.Dina.Id, Ct);
        RuleView broken = await ReadAsync(rule);
        await Rules.MakeAsync(Cast.Mona, RuleForm.From(broken, RuleHolder.OfProject(Cast.ProjectId)));
        Assert.Equal((RuleHealth.SkipsActions, broken.Version), ((await ReadAsync(rule)).Health, (await ReadAsync(rule)).Version));

        await SeatAsync(Cast.Dina, Cast.StudioId);
        Assert.Equal((1, 0), await ToldAsync(Cast.Sami));
        Assert.Equal(RuleFaultReason.LeftTeam, Assert.Single((await ReadAsync(rule)).Faults).Reason);

        RuleForm renamed = RuleForm.From(await ReadAsync(rule), RuleHolder.OfProject(Cast.ProjectId));
        renamed.Name = "Hand over";
        renamed.Actions.Add(RuleCast.Set(WorkStatus.InProgress));
        await Rules.MakeAsync(Cast.Mona, renamed);
        Assert.Equal(RuleFaultReason.LeftTeam, Assert.Single((await ReadAsync(rule)).Faults).Reason);

        renamed = RuleForm.From(await ReadAsync(rule), RuleHolder.OfProject(Cast.ProjectId));
        renamed.Actions.RemoveAt(1);
        await Rules.MakeAsync(Cast.Mona, renamed);
        RuleForm chosen = RuleForm.From(await ReadAsync(rule), RuleHolder.OfProject(Cast.ProjectId));
        chosen.Actions[0].IsPersonChosen = true;
        await Rules.MakeAsync(Cast.Mona, chosen);
        RuleView mended = await ReadAsync(rule);
        Assert.Empty(mended.Faults);
        await Rules.MakeAsync(Cast.Mona, RuleForm.From(mended, RuleHolder.OfProject(Cast.ProjectId)));
        Assert.Equal(mended.Version, (await ReadAsync(rule)).Version);
        await AddAsync("Sketch");
        Assert.Equal([null], await Rules.SkippedAsync(rule));
        Assert.Equal((0, 0), await NewsAsync(Cast.Sami));

        await TeamsAsAdmin.RemoveMemberAsync(Cast.StudioId, Cast.Dina.Id, Ct);
        Assert.Equal(((1, 0), (1, 0)), (await ToldAsync(Cast.Sami), await NewsAsync(Cast.Sami)));
    }

    [Fact]
    public async Task Someone_made_a_Guest_breaks_the_actions_that_assign_them_until_they_are_a_member_again()
    {
        long rule = await Rules.MakeAsync(("Assign", RuleCast.Added), RuleCast.AssignTo(Cast.Dina));

        await SeatAsync(Cast.Dina, (Cast.ArtId, TeamRole.Guest));
        Assert.Equal((1, 0), await ToldAsync(Cast.Sami));
        Assert.Equal(RuleFaultReason.LeftTeam, Assert.Single((await ReadAsync(rule)).Faults).Reason);

        await SeatAsync(Cast.Dina, Cast.ArtId);
        await AddAsync("Sketch");
        Assert.Equal([null], await Rules.SkippedAsync(rule));
        Assert.Empty((await ReadAsync(rule)).Faults);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_a_rule_with_a_second_break_misses_reaches_its_open_page_and_tells_nobody(bool isOn)
    {
        long[] sections = [await Rules.AddSectionAsync("Doing"), await Rules.AddSectionAsync("Later")];
        long rule = await Rules.MakeAsync(("Sort", RuleCast.Added), RuleCast.MoveTo(sections[0]), RuleCast.MoveTo(sections[1]));
        await Rules.Of(Cast.Mona).SetOnAsync(new RuleSwitchForm { RuleId = rule, IsOn = isOn }, Ct);
        await RemoveSectionForGoodAsync(sections[0]);
        int told = isOn ? 1 : 0;
        Assert.Equal((told, 0), await ToldAsync(Cast.Sami));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Mona.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, Cast.ProjectId), signal.SignalAsync);
        await signal.DrainAsync();
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
            await db.Sections.Where(section => section.Id == sections[1]).ExecuteDeleteAsync(Ct);

        await CheckAsync(rule);

        await signal.WaitAsync();
        Assert.Equal((told, 0), await ToldAsync(Cast.Sami));
        await signal.DrainAsync();
        await CheckAsync(rule);
        await signal.AssertNoneAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stopped_rule_runs_again_once_it_is_repaired_or_what_it_names_is_back_and_catches_nothing_up(bool isRepaired)
    {
        (long rule, long notes) = await MakeAskingForNotesAsync(RuleCast.Added);
        await ListAsync(notes, isListed: false);
        long missed = await AddAsync("Missed");

        await MendAsync(isRepaired, (rule, notes));

        Assert.Equal(WorkStatus.Done, (await Rules.OutcomeAsync(await AddAsync("Seen"))).Status);
        Assert.Equal(WorkStatus.ToDo, (await Rules.OutcomeAsync(missed)).Status);
        Assert.Equal(RuleHealth.Works, (await ReadAsync(rule)).Health);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_day_that_came_while_the_rule_was_stopped_is_not_caught_up(bool isRepaired)
    {
        (long rule, long notes) = await MakeAskingForNotesAsync(RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE));
        (long missed, long later) = (await AddDueAsync("Missed", 10), await AddDueAsync("Later", 13));
        await ListAsync(notes, isListed: false);
        await ComeAsync(10);

        await MendAsync(isRepaired, (rule, notes));
        await StartDueAsync();
        await ComeAsync(13);

        Assert.Equal(WorkStatus.ToDo, (await Rules.OutcomeAsync(missed)).Status);
        Assert.Equal(WorkStatus.Done, (await Rules.OutcomeAsync(later)).Status);
    }

    [Fact]
    public async Task A_break_while_the_project_is_completed_is_told_once_it_is_open_again()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long rule = await Rules.MakeAsync(("Sort", RuleCast.Added), RuleCast.MoveTo(doing));
        await Cast.Workspace.Server.Api<IStatusUpdateService>(Cast.Mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = Cast.ProjectId, Value = StatusUpdateValue.Complete, Title = "Shipped" }, Ct);
        await CompleteAsync(isCompleted: true);

        await RemoveSectionForGoodAsync(doing);
        Assert.Equal((0, 0), await ToldAsync(Cast.Sami));
        Assert.Equal(RuleHealth.SkipsActions, (await ReadAsync(rule)).Health);

        await CompleteAsync(isCompleted: false);
        Assert.Equal((1, 0), await ToldAsync(Cast.Sami));
    }

    [Fact]
    public async Task Only_the_rules_that_name_what_was_removed_are_looked_over_and_a_warning_names_a_hundred_and_counts_the_rest()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long rule = await Rules.MakeAsync(("Sort", RuleCast.Added), RuleCast.MoveTo(doing));
        RuleForm asking = About(await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Campaign"));
        asking.Conditions!.Conditions.Add(new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = [$"{doing}"] });
        long digits = await Rules.MakeAsync(Cast.Mona, asking);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.Equal([rule], await db.RuleNamings.Where(naming => naming.Thing == RuleThing.Section && naming.ThingId == doing).Select(naming => naming.RuleId).ToListAsync(Ct));
        Assert.DoesNotContain(await db.RuleNamings.Where(naming => naming.RuleId == digits).ToListAsync(Ct), naming => naming.Thing == RuleThing.Section);

        Rule first = await db.Rules.Include(item => item.Actions).Include(item => item.Seats).Include(item => item.Namings).SingleAsync(item => item.Id == rule, Ct);
        db.Rules.AddRange(Enumerable.Range(1, RulesAndFormsInUse.MAX_NAMED + 1).Select(number => CopyOf(first, number)));
        await db.SaveChangesAsync(Ct);

        RulesAndFormsInUse used = await UsersOfAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Section, doing).In(Cast.ProjectId));
        Assert.Equal((RulesAndFormsInUse.MAX_NAMED, 2, 0), (used.Rules.Count, used.MoreCount, used.HiddenCount));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManySelected, () => UsersOfAsync(Cast.Sami, RuleUseQuery.Of(RuleThing.Project, Cast.ProjectId, Cast.ProjectId + 1)));
    }

    private static DateOnly Day(int day) => new(2026, 12, day);

    private Rule CopyOf(Rule rule, int number)
    {
        Rule copy = rule.Copy($"Copy {number}", rule.SavedAt);
        copy.MarkSaved(Cast.Mona.Id, rule.SavedAt);
        copy.Position = number + 1;
        return copy;
    }

    /// <summary>Has Mona make a Rule that closes tasks without notes, a Custom field, and answers the ids of the Rule and the field.</summary>
    private async Task<(long Rule, long Notes)> MakeAskingForNotesAsync(RuleTriggerForm trigger)
    {
        long notes = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        RuleForm form = FormOf(("Close", trigger), RuleCast.Set(WorkStatus.Done));
        form.Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.CustomField, CustomName = "Notes", CustomKind = CustomFieldKind.Text, Operator = FilterOperator.IsEmpty }] };
        return (await Rules.MakeAsync(Cast.Mona, form), notes);
    }

    private Task ListAsync(long fieldId, bool isListed) => Cast.Mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = fieldId, IsListed = isListed }, Ct);

    /// <summary>Takes the condition out of the Rule, or puts the field it asks for back on the list.</summary>
    private async Task MendAsync(bool isRepaired, (long Rule, long Notes) asking)
    {
        Assert.Equal(RuleHealth.Stops, (await ReadAsync(asking.Rule)).Health);
        if (!isRepaired)
        {
            await ListAsync(asking.Notes, isListed: true);
            return;
        }

        RuleForm form = RuleForm.From(await ReadAsync(asking.Rule), RuleHolder.OfProject(Cast.ProjectId));
        form.Conditions = null;
        await Rules.MakeAsync(Cast.Mona, form);
    }

    private async Task<long> AddDueAsync(string name, int day)
    {
        long task = await AddAsync(name);
        await Cast.Sami.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = task, Due = new DateUpdate(Day(day)) }, Ct);
        return task;
    }

    /// <summary>Starts the Rules that wait for a day of December, that day.</summary>
    private Task ComeAsync(int day)
    {
        Cast.MoveTo(Day(day));
        return StartDueAsync();
    }

    /// <summary>Starts the Rules whose day has come.</summary>
    private async Task StartDueAsync()
    {
        await Cast.Workspace.Server.RunCheckAsync<RuleDateWorker>();
        await Rules.RunAsync();
    }

    private Task CompleteAsync(bool isCompleted) => Cast.Mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = Cast.ProjectId, IsCompleted = isCompleted }, Ct);

    /// <summary>Has Mona move a task from one project to another, which then owns it.</summary>
    private async Task MoveAsync(long taskId, (long FromId, long ToId) projects)
    {
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = taskId, ProjectId = projects.ToId }, Ct);
        await Cast.Mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = taskId, ProjectId = projects.FromId }, Ct);
    }

    /// <summary>Has the admin delete and purge the items.</summary>
    private async Task PurgeAsync(DeletedKind kind, params long[] ids)
    {
        foreach (long id in ids)
        {
            await (kind == DeletedKind.Project ? AdminDeletions.DeleteProjectAsync(id, Ct) : AdminDeletions.DeleteTaskAsync(id, Ct));
            await AdminDeletions.PurgeAsync(new DeletedItemForm { Kind = kind, Id = id }, Ct);
        }
    }

    /// <summary>What the things a Rule misses are called to <paramref name="reader" />.</summary>
    private async Task<IEnumerable<string?>> NamesAsync(TestWorkspace.Member reader, long ruleId) =>
        (await Rules.Of(reader).GetRulesAsync(Cast.ProjectId, Ct)).Rules.Single(rule => rule.Id == ruleId).Faults.Select(fault => fault.Name);

    private async Task CheckAsync(long ruleId)
    {
        await using AsyncServiceScope scope = Cast.Workspace.Server.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IJobHandler<CheckRules>>().HandleAsync(new CheckRules([ruleId]), Ct);
    }
}
