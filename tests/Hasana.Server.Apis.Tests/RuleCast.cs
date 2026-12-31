using System.Text.Json;
using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Application.Jobs;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Jobs;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the tests of Rules do again and again with <paramref name="cast" />.</summary>
internal sealed class RuleCast(ArtTeamCast cast)
{
    /// <summary>The most jobs one test's Rules take.</summary>
    private const int MAX_RUNS = 400;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Started by a task added to the project.</summary>
    public static RuleTriggerForm Added => new() { Kind = RuleTriggerKind.AddedToProject };

    /// <summary>Started by a move to any section.</summary>
    public static RuleTriggerForm MovedAnywhere => new() { Kind = RuleTriggerKind.MovedToSection };

    /// <summary>Started by any completed status.</summary>
    public static RuleTriggerForm Completed => new() { Kind = RuleTriggerKind.StatusSet, Choice = RuleTriggerChoice.AnyCompleted };

    /// <summary>Started by a move to the section with <paramref name="sectionId" />.</summary>
    public static RuleTriggerForm MovedTo(long sectionId) => new() { Kind = RuleTriggerKind.MovedToSection, Choice = RuleTriggerChoice.Chosen, SectionId = sectionId };

    /// <summary>Started by <paramref name="status" />, or any status when null.</summary>
    public static RuleTriggerForm Gets(WorkStatus? status) =>
        new() { Kind = RuleTriggerKind.StatusSet, Choice = status is null ? RuleTriggerChoice.Any : RuleTriggerChoice.Chosen, Status = status };

    /// <summary>Started by <paramref name="day" />, counted from <paramref name="date" />.</summary>
    public static RuleTriggerForm Comes(RuleDate date, RuleDay day) => new() { Kind = RuleTriggerKind.DateComing, Date = date, Day = day };

    /// <summary>Started by a task that lands in an Intake in the way <paramref name="landing" /> says.</summary>
    public static RuleTriggerForm Lands(RuleTriggerChoice landing = RuleTriggerChoice.Any) => new() { Kind = RuleTriggerKind.LandedInIntake, Choice = landing };

    public static RuleActionForm ForwardTo(long teamId) => new() { Kind = RuleActionKind.Forward, TeamId = teamId };

    public static RuleActionForm Ask(string question) => new() { Kind = RuleActionKind.AskRequester, Comment = question };

    public static RuleActionForm MoveTo(long sectionId) => new() { Kind = RuleActionKind.MoveToSection, SectionId = sectionId };

    public static RuleActionForm Set(WorkStatus status) => new() { Kind = RuleActionKind.SetStatus, Status = status };

    public static RuleActionForm AssignTo(TestWorkspace.Member member) => new() { Kind = RuleActionKind.Assign, PersonId = member.Id };

    public static RuleActionForm SendTo(long teamId) => new() { Kind = RuleActionKind.Assign, TeamId = teamId };

    public static RuleActionForm Say(string comment, RuleRoles mentioned = RuleRoles.None) => new() { Kind = RuleActionKind.AddComment, Comment = comment, Roles = mentioned };

    public static RuleActionForm Follow(RuleRoles roles, params TestWorkspace.Member[] people) =>
        new() { Kind = RuleActionKind.AddFollowers, FollowerIds = people.Select(person => person.Id).ToList(), Roles = roles };

    public static RuleActionForm AnswerField(long fieldId, string text) => new() { Kind = RuleActionKind.SetField, FieldId = fieldId, FieldText = text };

    public static RuleActionForm PickOption(long fieldId, long optionId) => new() { Kind = RuleActionKind.SetField, FieldId = fieldId, OptionId = optionId };

    public static RuleActionForm ClearField(long fieldId) => new() { Kind = RuleActionKind.ClearField, FieldId = fieldId };

    public static RuleActionForm AddTag(long tagId) => new() { Kind = RuleActionKind.AddTag, TagId = tagId };

    public static RuleActionForm RemoveTag(long tagId) => new() { Kind = RuleActionKind.RemoveTag, TagId = tagId };

    /// <summary>Sets <paramref name="date" /> to <paramref name="day" />, counted from the day the Rule runs.</summary>
    public static RuleActionForm SetDate(RuleDate date, RuleDay day) => new() { Kind = RuleActionKind.SetDate, Date = date, Day = day };

    /// <summary>Sets <paramref name="date" /> to a day counted from a date of the task.</summary>
    public static RuleActionForm SetDate(RuleDate date, (RuleDay Day, RuleDate From) counted) => new() { Kind = RuleActionKind.SetDate, Date = date, Day = counted.Day, CountedFrom = counted.From };

    public static RuleActionForm ClearDate(RuleDate date) => new() { Kind = RuleActionKind.ClearDate, Date = date };

    public static RuleActionForm AddTo(long projectId, long? sectionId = null) => new() { Kind = RuleActionKind.AddToProject, ProjectId = projectId, SectionId = sectionId };

    public static RuleActionForm RemoveFromProject() => new() { Kind = RuleActionKind.RemoveFromProject };

    public static RuleActionForm AddSubtasks(params RuleNewTaskForm[] subtasks) => new() { Kind = RuleActionKind.AddSubtasks, NewTasks = [.. subtasks] };

    public static RuleActionForm CreateIn(long projectId, RuleNewTaskForm task) => new() { Kind = RuleActionKind.CreateTask, ProjectId = projectId, NewTasks = [task] };

    public static RuleActionForm Expect(params RuleExpectedForm[] items) => new() { Kind = RuleActionKind.AddExpected, Expected = [.. items] };

    /// <summary>Starts a cast on a server that runs every background worker.</summary>
    public static async Task<(ArtTeamCast Cast, RuleCast Rules)> StartWithWorkersAsync(PostgresContainer postgres)
    {
        ArtTeamCast cast = await ArtTeamCast.StartWithWorkersAsync(postgres);
        return (cast, new RuleCast(cast));
    }

    /// <summary>The Rules as <paramref name="member" /> calls them.</summary>
    public IRuleService Of(TestWorkspace.Member member) => cast.Workspace.Server.Api<IRuleService>(member.Browser);

    /// <summary>Has Mona make a Rule in the cast's project.</summary>
    public Task<long> MakeAsync((string Name, RuleTriggerForm Trigger) rule, params RuleActionForm[] actions) =>
        MakeAsync(cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(cast.ProjectId), Name = rule.Name, Trigger = rule.Trigger, Actions = [.. actions] });

    /// <summary>Has Dina make a Rule in the Intake of Art.</summary>
    public Task<long> MakeInIntakeAsync((string Name, RuleTriggerForm Trigger) rule, params RuleActionForm[] actions) => MakeAsync(cast.Dina, InIntake(rule, actions));

    /// <summary>A Rule of the Intake of Art to make.</summary>
    public RuleForm InIntake((string Name, RuleTriggerForm Trigger) rule, params RuleActionForm[] actions) => new() { Holder = RuleHolder.OfIntake(cast.ArtId), Name = rule.Name, Trigger = rule.Trigger, Actions = [.. actions] };

    /// <summary>Has Mona add a task to the cast's project and assign it to Art, in whose Intake it lands.</summary>
    public async Task<long> LandAsync(string name)
    {
        long task = await cast.Mona.QuickAddAsync(cast.ProjectId, name);
        await cast.Mona.AssignTeamAsync(task, cast.ArtId);
        return task;
    }

    /// <summary>Has <paramref name="member" /> make <paramref name="form" />.</summary>
    public async Task<long> MakeAsync(TestWorkspace.Member member, RuleForm form) => (await Of(member).SaveRuleAsync(form, Ct)).Id;

    /// <summary>Adds a section to a project, the cast's when null.</summary>
    public async Task<long> AddSectionAsync(string name, long? projectId = null)
    {
        IProjectService projects = cast.Workspace.Server.Api<IProjectService>(cast.Mona.Browser);
        await projects.AddSectionAsync(new NewSectionForm { ProjectId = projectId ?? cast.ProjectId, Name = name }, Ct);
        await using HasanaDbContext db = cast.Workspace.OpenDatabase();
        return await db.Sections.Where(section => section.ProjectId == (projectId ?? cast.ProjectId) && section.Name == name).Select(section => section.Id).SingleAsync(Ct);
    }

    /// <summary>Adds the Tag called <paramref name="name" /> to the cast's project.</summary>
    public async Task<long> AddTagToProjectAsync(string name)
    {
        await cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = cast.ProjectId, Name = name }, Ct);
        return (await Of(cast.Mona).GetRuleChoicesAsync(cast.ProjectId, null, Ct)).Tags.Single(tag => tag.Name == name).Id;
    }

    /// <summary>Runs the Rules on <paramref name="server" />, or the cast's own, until none waits to run or to be looked over. The clock moves only to the time a failed run is tried again.</summary>
    public async Task RunAsync(HasanaSession? server = null)
    {
        FakeTimeProvider clock = server?.Clock ?? cast.Workspace.Server.Clock;
        using DueJobs due = DueOn(server ?? cast.Workspace.Server);
        await using HasanaDbContext db = cast.Workspace.OpenDatabase();
        for (int runs = 0; await NextAsync(db) is { } next; runs++)
        {
            Assert.True(runs < MAX_RUNS, $"The Rules never come to an end: job {next.Id} {next.Type}, attempt {next.Attempts}, leased until {next.LeasedUntil}: {next.LastError}");
            if (await due.TryRunNextAsync())
                continue;

            if (next.RunAt > clock.GetUtcNow())
                clock.SetUtcNow(next.RunAt);
        }

        Assert.Empty(await db.Jobs.Where(job => (job.Type == typeof(RunRules).FullName || job.Type == typeof(CheckRules).FullName) && job.FailedAt != null).Select(job => job.LastError).ToListAsync(Ct));
    }

    /// <summary>Runs the Rules until <paramref name="count" /> runs failed and wait for another attempt.</summary>
    public async Task RunUntilFailedAsync(int count)
    {
        using DueJobs due = DueOn(cast.Workspace.Server);
        await using HasanaDbContext db = cast.Workspace.OpenDatabase();
        await due.RunUntilAsync(async () => await Waiting<RunRules>(db).CountAsync(job => job.LastError != null && job.LeasedUntil == null, Ct) >= count, "The Rules did not fail");
    }

    /// <summary>How many runs of Rules wait.</summary>
    public async Task<int> CountWaitingAsync()
    {
        await using HasanaDbContext db = cast.Workspace.OpenDatabase();
        return await Waiting<RunRules>(db).CountAsync(Ct);
    }

    /// <summary>The names of the Rules that wait to run, those of one run in their order, which then never run.</summary>
    public async Task<IReadOnlyList<string>> TakeWaitingAsync()
    {
        await using HasanaDbContext db = cast.Workspace.OpenDatabase();
        List<string> payloads = await Waiting<RunRules>(db).OrderBy(job => job.Id).Select(job => job.Payload).ToListAsync(Ct);
        await Waiting<RunRules>(db).ExecuteDeleteAsync(Ct);
        Dictionary<long, string> names = await db.Rules.ToDictionaryAsync(rule => rule.Id, rule => rule.Name, Ct);
        return payloads.SelectMany(payload => JsonSerializer.Deserialize<RunRules>(payload, JsonSerializerOptions.Web)!.RuleIds).Select(ruleId => names[ruleId]).ToList();
    }

    /// <summary>The status of the task and the name of its section in the cast's project, once the Rules ran.</summary>
    public async Task<(WorkStatus Status, string? Section)> OutcomeAsync(long taskId)
    {
        await RunAsync();
        TaskDetail task = await cast.Mona.Tasks.GetTaskAsync(taskId, Ct);
        return (task.Status, task.Homes.Single(home => home.ProjectId == cast.ProjectId).SectionName);
    }

    /// <summary>The task's activity history as <paramref name="reader" /> sees it.</summary>
    public Task<IReadOnlyList<ActivityView>> HistoryAsync(TestWorkspace.Member reader, long taskId) =>
        cast.Workspace.Server.Api<ITaskActivityService>(reader.Browser).GetActivityAsync(taskId, Ct);

    /// <summary>The items about the task in the Inbox of <paramref name="member" />, queue by queue.</summary>
    public async Task<IReadOnlyList<(InboxQueue Queue, InboxItemView Item)>> InboxAsync(TestWorkspace.Member member, long taskId)
    {
        IInboxService inbox = cast.Workspace.Server.Api<IInboxService>(member.Browser);
        List<(InboxQueue Queue, InboxItemView Item)> found = [];
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            found.AddRange((await inbox.GetItemsAsync(queue, Ct)).Where(item => item.TaskId == taskId).Select(item => (queue, item)));

        return found;
    }

    /// <summary>What the actions of the newest run of the Rule came to, as Mona reads it: why each was skipped, null for done.</summary>
    public async Task<IReadOnlyList<Refusal?>> SkippedAsync(long ruleId)
    {
        await RunAsync();
        RuleRunList runs = await Of(cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = ruleId }, Ct);
        return runs.Runs[0].Actions.Select(action => action.SkippedFor).ToList();
    }

    /// <summary>Has Mona set the status of the task and lets the Rules run.</summary>
    public async Task StartAsync(long taskId, WorkStatus status = WorkStatus.InProgress)
    {
        await cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, Ct);
        await RunAsync();
    }

    /// <summary>Has Mona move the task to a section of the cast's project, or to none.</summary>
    public Task MoveAsync(long taskId, long? sectionId) =>
        cast.Mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = taskId, ProjectId = cast.ProjectId, SectionId = sectionId }, Ct);

    /// <summary>The due jobs that run Rules or look them over.</summary>
    private static DueJobs DueOn(HasanaSession server) => new(server, JobRunner<RunRules>.Type, JobRunner<CheckRules>.Type);

    /// <summary>The first job that runs Rules or looks them over and has not ended.</summary>
    private static Task<Job?> NextAsync(HasanaDbContext db) =>
        Waiting<RunRules>(db).Concat(Waiting<CheckRules>(db)).AsNoTracking().OrderBy(job => job.RunAt).ThenBy(job => job.Id).FirstOrDefaultAsync(Ct);

    private static IQueryable<Job> Waiting<T>(HasanaDbContext db) => db.Jobs.Where(job => job.Type == typeof(T).FullName && job.FailedAt == null);
}
