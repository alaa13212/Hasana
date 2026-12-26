using System.Text.Json;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Jobs;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Jobs;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>What Hasana reminds of as a day starts, sent from the Reminder hour. The organisation is in Riyadh, 3 hours ahead of UTC, and starts on Tuesday 8 December 2026.</summary>
[Collection<OrganisationTests>]
public sealed class PushReminderTests(PostgresContainer postgres) : PushTestsBase(postgres)
{
    private static readonly DateOnly TOMORROW = new(2026, 12, 9);

    [Fact]
    public async Task A_reminder_is_in_the_Inbox_from_the_start_of_the_day_and_goes_out_at_the_Reminder_hour()
    {
        await RemindAsync();
        Assert.Contains(await HudaInbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct), item => item.Kind == NoticeKind.DecisionDueSoon);

        await SendAtAsync(new TimeOnly(7, 59));
        Assert.Empty(Service.MessagesOf(Phone));
        await SendAtAsync(new TimeOnly(8, 0));
        await SendAtAsync(new TimeOnly(9, 0));

        Assert.Equal("Which blue?", Of(Assert.Single(Service.MessagesOf(Phone)), "body"));
    }

    [Fact]
    public async Task A_reminder_seen_before_the_Reminder_hour_is_not_sent()
    {
        await RemindAsync();
        await HudaInbox.MarkQueueSeenAsync(InboxQueue.ReviewsForMe, Ct);

        await SendAtAsync(new TimeOnly(8, 0));

        Assert.Empty(Service.MessagesOf(Phone));
    }

    [Fact]
    public async Task A_waiting_reminder_follows_a_changed_Reminder_hour_and_goes_at_once_when_it_passed()
    {
        await RemindAsync();
        await ChangeSettingsAsync(form => form.ReminderHour = 10);
        await SendAtAsync(new TimeOnly(9, 30));
        Assert.Empty(Service.MessagesOf(Phone));

        await ChangeSettingsAsync(form => form.ReminderHour = 9);
        await SendAtAsync(new TimeOnly(9, 30));

        Assert.Single(Service.MessagesOf(Phone));
    }

    [Theory]
    [InlineData(0, "3 tasks in Studio's Intake have passed the triage target")]
    [InlineData(1, "2 tasks in Studio's Intake have passed the triage target")]
    public async Task A_group_of_reminders_goes_out_at_the_Reminder_hour_as_one_message_that_counts_those_not_seen_by_then(int seen, string sentence)
    {
        long studio = await Workspace.CreateTeamAsync("Studio");
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = studio, PersonId = Huda.Id, Role = TeamRole.Lead }, Ct);
        for (int task = 0; task < 3; task++)
            await Mona.AssignTeamAsync(await Mona.QuickAddAsync(ProjectId, $"Poster {task}"), studio);
        await PassAsync(MINUTE);
        await HudaInbox.MarkQueueSeenAsync(InboxQueue.TeamIntake, Ct);
        int before = Service.MessagesOf(Phone).Count;
        DateOnly later = TOMORROW.AddDays(7);
        MoveTo(later, new TimeOnly(0, 1));
        await PushOf(Huda).TurnOnAsync(Phone.Form, Ct);
        await Workspace.Server.RunCheckAsync<TriageReminderWorker>();
        foreach (InboxItemView item in (await HudaInbox.GetItemsAsync(InboxQueue.TeamIntake, Ct)).Where(item => item.Kind == NoticeKind.TriageTargetPassed).Take(seen))
            await HudaInbox.MarkSeenAsync(item.Id, Ct);

        MoveTo(later, new TimeOnly(7, 59));
        await Workspace.Server.SendDueNoticesAsync();
        Assert.Equal(before, Service.MessagesOf(Phone).Count);
        MoveTo(later, new TimeOnly(8, 0));
        await Workspace.Server.SendDueNoticesAsync();
        await PassAsync(MINUTE);

        Assert.Equal(sentence, Plain(Of(Assert.Single(Service.MessagesOf(Phone).Skip(before)), "title")));
    }

    [Fact]
    public async Task Something_new_about_the_task_goes_out_before_the_Reminder_hour_without_the_reminder()
    {
        await RemindAsync();
        await MentionHudaAsync("early");
        await SendAtAsync(new TimeOnly(1, 0));
        Assert.StartsWith("early", Of(Assert.Single(Service.MessagesOf(Phone)), "body"), StringComparison.Ordinal);

        await SendAtAsync(new TimeOnly(8, 0));

        Assert.Equal("Which blue?", Of(Service.MessagesOf(Phone)[^1], "body"));
        Assert.Equal(2, Service.MessagesOf(Phone).Count);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task What_a_Rule_did_waits_for_the_Reminder_hour_only_when_a_date_started_it_or_the_Rule_that_set_it_off(bool isStartedByDay, bool isSetOffByRule)
    {
        long waiting = await Mona.QuickAddAsync(ProjectId, "Ink the hero");
        await Huda.AssignAsync(waiting, Huda.Id);
        await Workspace.Server.Api<IDependencyService>(Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = waiting, OtherTaskId = TaskId, Direction = DependencyDirection.BlockedBy }, Ct);
        await Workspace.Server.Api<IRuleService>(Mona.Browser).SaveRuleAsync(new RuleForm
        {
            Holder = RuleHolder.OfProject(ProjectId),
            Name = "Finish",
            Trigger = isStartedByDay && !isSetOffByRule ? RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE) : RuleCast.Gets(WorkStatus.InProgress),
            CanBeSetOffByRules = isSetOffByRule,
            Actions = [RuleCast.Set(WorkStatus.Done)],
        }, Ct);
        if (isSetOffByRule)
        {
            await Workspace.Server.Api<IRuleService>(Mona.Browser).SaveRuleAsync(new RuleForm
            {
                Holder = RuleHolder.OfProject(ProjectId),
                Name = "Start",
                Trigger = RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE),
                Actions = [RuleCast.Set(WorkStatus.InProgress)],
            }, Ct);
        }

        await Mona.AssignAsync(TaskId, Mona.Id);
        await Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(TaskId, TOMORROW), Ct);
        MoveTo(new TimeOnly(6, 0));
        if (isStartedByDay)
            await Workspace.Server.RunCheckAsync<RuleDateWorker>();
        else
            await Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = TaskId, Status = WorkStatus.InProgress }, Ct);

        HashSet<long> handled = new();
        await RunRulesAsync(handled);
        await RunRulesAsync(handled);
        Assert.Contains(await HudaInbox.GetItemsAsync(InboxQueue.WaitingOnOthers, Ct), item => item.Kind == NoticeKind.BlockingTaskCompleted);
        await SendAtAsync(new TimeOnly(6, 1));

        Assert.Equal(isStartedByDay ? 0 : 1, Service.MessagesOf(Phone).Count);
        await SendAtAsync(new TimeOnly(8, 0));
        Assert.Single(Service.MessagesOf(Phone));
    }

    /// <summary>Has Hasana remind Huda, as tomorrow starts, of a decision she is to make the day after; nothing else waits to be sent.</summary>
    private async Task RemindAsync()
    {
        await Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = TaskId, Question = "Which blue?", DeciderId = Huda.Id, AnswerBy = TOMORROW.AddDays(1) }, Ct);
        await HudaInbox.MarkQueueSeenAsync(InboxQueue.ReviewsForMe, Ct);
        await PassAsync(MINUTE);
        MoveTo(new TimeOnly(0, 1));
        await Workspace.Server.RunCheckAsync<ReviewReminderWorker>();
    }

    private async Task SendAtAsync(TimeOnly time)
    {
        MoveTo(time);
        await Workspace.Server.SendDueNoticesAsync();
    }

    /// <summary>Moves the clock to <paramref name="time" /> tomorrow in Riyadh.</summary>
    private void MoveTo(TimeOnly time) => MoveTo(TOMORROW, time);

    /// <summary>Moves the clock to <paramref name="time" /> on <paramref name="day" /> in Riyadh.</summary>
    private void MoveTo(DateOnly day, TimeOnly time) => Workspace.Server.Clock.SetUtcNow(new DateTimeOffset(day.ToDateTime(time), TimeSpan.FromHours(3)).ToUniversalTime());

    /// <summary>Runs the Rules that wait, except the jobs in <paramref name="handled" />, and adds those it ran.</summary>
    private async Task RunRulesAsync(HashSet<long> handled)
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        List<Job> waiting = await db.Jobs.AsNoTracking().Where(job => job.Type == typeof(RunRules).FullName).ToListAsync(Ct);
        foreach (Job job in waiting.Where(job => handled.Add(job.Id)))
        {
            await using AsyncServiceScope scope = Workspace.Server.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IJobHandler<RunRules>>().HandleAsync(JsonSerializer.Deserialize<RunRules>(job.Payload, JsonSerializerOptions.Web)!, Ct);
        }
    }
}
