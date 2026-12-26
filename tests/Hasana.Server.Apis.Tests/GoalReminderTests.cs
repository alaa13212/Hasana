using System.Net;
using Hasana.Application.Deletion;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.MyWork;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Goals;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>When the goals of <see cref="GoalStatusUpdateTestsBase" />, made in December 2026 for the year 2027, remind their owners, and how their Status cadence changes.</summary>
[Collection<OrganisationTests>]
public sealed class GoalReminderTests(PostgresContainer postgres) : GoalStatusUpdateTestsBase(postgres, isIsolated: true)
{
    private static readonly DateOnly JANUARY_DUE = new(2027, 1, 31);
    private static readonly DateOnly FEBRUARY_DUE = new(2027, 2, 28);
    private static readonly DateOnly MARCH_DUE = new(2027, 3, 31);
    private static readonly DateOnly YEAR_DUE = new(2027, 12, 30);
    private static readonly TimeSpan HELD = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task The_owner_is_reminded_once_on_the_last_Working_day_of_each_month_without_an_update_and_a_missed_one_tells_nobody()
    {
        Assert.Equal(StatusCadence.Monthly, (await Goals(Mona).GetGoalAsync(Goal, Ct)).StatusCadence);
        await CheckOnAsync(new DateOnly(2026, 12, 31));
        await CheckOnAsync(new DateOnly(2027, 1, 30));
        Assert.Empty(await RemindersAsync(Mona));

        await CheckOnAsync(JANUARY_DUE);
        await CheckOnAsync(JANUARY_DUE);
        await CheckOnAsync(JANUARY_DUE.AddDays(1));

        InboxItemView reminder = Assert.Single(await RemindersAsync(Mona));
        Assert.Equal((NoticeKind.GoalStatusUpdateDue, Goal, "A status update for the goal Grow signups is due", false), (reminder.Kind, reminder.GoalId, Plain(reminder), reminder.Standing.IsSettled));
        await Workspace.Server.Api<IPersonLanguageService>(BrowserOf(Mona)).SaveAsync(Language.ARABIC, Ct);
        Assert.Equal("تحديث حالة الهدف Grow signups مستحق", Plain(Assert.Single(await RemindersAsync(Mona))));
        Assert.Empty(await RemindersAsync(Lina));
        Assert.Empty(await ItemsAsync(Lina, InboxQueue.Activity));
        Assert.Empty((await TodayAsync(Mona)).StatusUpdates);

        await PostAsync();
        Assert.True(Assert.Single(await RemindersAsync(Mona)).Standing.IsSettled);
        await CheckOnAsync(FEBRUARY_DUE);
        Assert.Single(await RemindersAsync(Mona));
        await CheckOnAsync(MARCH_DUE);
        Assert.Equal([MARCH_DUE, JANUARY_DUE], await DaysAsync(Mona));
    }

    [Fact]
    public async Task The_end_of_the_period_is_reminded_of_with_the_cadence_off_and_a_goal_turning_overdue_tells_nobody()
    {
        await SetCadenceAsync((Goal, StatusCadence.Off));

        await CheckOnAsync(YEAR_DUE.AddDays(-1));
        Assert.Empty(await RemindersAsync(Mona));
        await CheckOnAsync(YEAR_DUE);
        await CheckOnAsync(new DateOnly(2028, 1, 2));
        await CheckOnAsync(new DateOnly(2028, 1, 31));

        InboxItemView reminder = Assert.Single(await RemindersAsync(Mona));
        Assert.Equal((NoticeKind.GoalPeriodEnding, "The period of the goal Grow signups is ending and the goal is still open", false), (reminder.Kind, Plain(reminder), reminder.Standing.IsSettled));
        Assert.Empty(await ItemsAsync(Lina, InboxQueue.Activity));
        Assert.Empty((await TodayAsync(Mona)).StatusUpdates);

        await SetPeriodAsync(new GoalYear(new DateOnly(2028, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1));
        Assert.True(Assert.Single(await RemindersAsync(Mona)).Standing.IsSettled);
    }

    [Fact]
    public async Task Both_reminders_on_one_day_are_one_item_that_waits_until_both_are_done_and_the_cadence_goes_on_after_the_period()
    {
        await CheckOnAsync(YEAR_DUE);

        InboxItemView reminder = Assert.Single(await RemindersAsync(Mona));
        Assert.Equal((NoticeKind.GoalPeriodEndingWithUpdateDue, "The period of the goal Grow signups is ending, the goal is still open and a status update for it is due"), (reminder.Kind, Plain(reminder)));
        await PostAsync();
        Assert.False(Assert.Single(await RemindersAsync(Mona)).Standing.IsSettled);

        await CheckOnAsync(new DateOnly(2028, 1, 31));
        Assert.Equal([NoticeKind.GoalStatusUpdateDue, NoticeKind.GoalPeriodEndingWithUpdateDue], (await RemindersAsync(Mona)).Select(item => item.Kind));
        await UpdatesNow(Mona).CloseAsync(new GoalClosingForm { GoalId = Goal, Result = GoalStatus.Achieved }, Ct);
        Assert.All(await RemindersAsync(Mona), item => Assert.True(item.Standing.IsSettled));
    }

    [Fact]
    public async Task Without_an_owner_the_team_s_own_lead_and_Dispatchers_are_reminded_or_the_nearest_lead_above_and_the_admins_for_an_Organisation_goal()
    {
        TestWorkspace.Member dina = await Workspace.AddPersonToAsync("Dina Saleh", (Art, TeamRole.Dispatcher));
        TestWorkspace.Member sara = await Workspace.AddPersonToAsync("Sara Nasser", (Studio, TeamRole.Lead));
        long print = await Workspace.CreateTeamAsync("Print", Studio);
        long flyers = await Goals(sara).CreateGoalAsync(new NewGoalForm { Name = "Flyers", TeamId = print, Period = (await Goals(sara).GetGoalAsync(Goal, Ct)).Period }, Ct);
        await Goals(Lina).SetOwnerAsync(new GoalOwnerForm { GoalId = Goal, PersonId = null }, Ct);
        await Goals(sara).SetOwnerAsync(new GoalOwnerForm { GoalId = flyers, PersonId = null }, Ct);
        await Goals(Workspace.Admin).SetOwnerAsync(new GoalOwnerForm { GoalId = OrganisationGoal, PersonId = null }, Ct);

        await CheckOnAsync(JANUARY_DUE);

        foreach ((TestWorkspace.Member member, long goal) in new[] { (Lina, Goal), (dina, Goal), (sara, flyers), (Workspace.Admin, OrganisationGoal) })
        {
            InboxItemView reminder = Assert.Single(await RemindersAsync(member));
            Assert.Equal((goal, false), (reminder.GoalId, reminder.Standing.IsSettled));
        }

        Assert.Empty(await RemindersAsync(Mona));
        await GoalsNow(Lina).SetOwnerAsync(new GoalOwnerForm { GoalId = Goal, PersonId = Mona.Id }, Ct);
        Assert.True(Assert.Single(await RemindersAsync(dina)).Standing.IsSettled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Closing_or_deleting_stops_the_reminders_and_bringing_the_goal_back_starts_them_over(bool isDeleted)
    {
        MoveTo(new DateOnly(2027, 1, 5));
        await (isDeleted ? GoalsNow(Lina).DeleteAsync(Goal, Ct) : UpdatesNow(Mona).CloseAsync(new GoalClosingForm { GoalId = Goal, Result = GoalStatus.Missed }, Ct));
        await CheckOnAsync(JANUARY_DUE);
        await CheckOnAsync(new DateOnly(2027, 2, 10));
        Assert.Empty(await RemindersAsync(Mona));

        await (isDeleted
            ? Workspace.Server.Api<IDeletionService>(BrowserOf(Workspace.Admin)).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Goal, Id = Goal }, Ct)
            : UpdatesNow(Mona).ReopenAsync(Goal, Ct));

        await CheckOnAsync(new DateOnly(2027, 2, 11));
        await CheckOnAsync(FEBRUARY_DUE);
        Assert.Empty(await RemindersAsync(Mona));
        await CheckOnAsync(MARCH_DUE);
        Assert.Equal([MARCH_DUE], await DaysAsync(Mona));
    }

    [Fact]
    public async Task A_reminder_missed_while_the_server_was_down_goes_out_once_but_not_for_an_update_deleted_or_a_period_changed_since()
    {
        await CheckOnAsync(new DateOnly(2027, 2, 3));
        await CheckOnAsync(new DateOnly(2027, 2, 4));
        Assert.Equal([new DateOnly(2027, 2, 3)], await DaysAsync(Mona));

        long update = await PostAsync();
        await CheckOnAsync(FEBRUARY_DUE);
        MoveTo(new DateOnly(2027, 3, 2));
        await UpdatesNow(Mona).DeleteAsync(update, Ct);
        await SetPeriodAsync(GoalPeriod.Between(new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 20)));
        await CheckOnAsync(new DateOnly(2027, 3, 3));

        Assert.Single(await RemindersAsync(Mona));
    }

    [Fact]
    public async Task Another_work_week_neither_sends_a_reminder_again_nor_settles_it()
    {
        await SetCadenceAsync((Goal, StatusCadence.Off));
        await CheckOnAsync(YEAR_DUE);

        await using HasanaDbContext db = Workspace.OpenDatabase();
        DayOfWeek[] workWeek = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
        await db.Organisations.ExecuteUpdateAsync(set => set.SetProperty(organisation => organisation.WorkWeek, workWeek), Ct);
        await CheckOnAsync(YEAR_DUE.AddDays(1));
        await CheckOnAsync(new DateOnly(2028, 3, 1));

        Assert.False(Assert.Single(await RemindersAsync(Mona)).Standing.IsSettled);
    }

    [Fact]
    public async Task Another_goal_year_leaves_the_due_days_that_passed_behind()
    {
        await SetCadenceAsync((Goal, StatusCadence.Quarterly));
        await CheckOnAsync(MARCH_DUE);
        MoveTo(new DateOnly(2027, 8, 2));
        await PostAsync();
        MoveTo(new DateOnly(2027, 12, 6));

        await StartGoalYearInAsync(3);
        await CheckOnAsync(new DateOnly(2027, 12, 7));
        Assert.Single(await RemindersAsync(Mona));

        await CheckOnAsync(new DateOnly(2028, 2, 29));
        Assert.Equal([new DateOnly(2028, 2, 29), MARCH_DUE], await DaysAsync(Mona));
    }

    [Fact]
    public async Task Moving_the_goal_to_a_period_that_has_not_begun_settles_the_reminder_of_its_update()
    {
        await CheckOnAsync(JANUARY_DUE);
        await SetPeriodAsync(GoalPeriod.Between(new DateOnly(2027, 4, 1), new DateOnly(2027, 6, 30)));

        Assert.True(Assert.Single(await RemindersAsync(Mona)).Standing.IsSettled);
        MoveTo(new DateOnly(2027, 4, 1));
        Assert.True(Assert.Single(await RemindersAsync(Mona)).Standing.IsSettled);
    }

    [Fact]
    public async Task A_period_shortened_to_end_today_is_reminded_of_after_the_cadence_s_reminder_went_out()
    {
        await CheckOnAsync(JANUARY_DUE);
        await SetPeriodAsync(GoalPeriod.Between(new DateOnly(2027, 1, 1), JANUARY_DUE));
        await CheckOnAsync(JANUARY_DUE);
        await CheckOnAsync(JANUARY_DUE);

        IReadOnlyList<InboxItemView> reminders = await RemindersAsync(Mona);
        Assert.Equal([NoticeKind.GoalPeriodEnding, NoticeKind.GoalStatusUpdateDue], reminders.Select(item => item.Kind).Order().Reverse());
        Assert.All(reminders, item => Assert.False(item.Standing.IsSettled));
    }

    [Fact]
    public async Task Two_servers_checking_at_once_remind_once()
    {
        MoveTo(YEAR_DUE);

        await CheckWhileHeldAsync(checks: 2, _ => Task.CompletedTask);

        Assert.Single(await RemindersAsync(Mona));
    }

    [Fact]
    public async Task A_goal_closed_while_a_check_runs_is_not_reminded_of()
    {
        long update = await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.OnTrack)), Ct);
        MoveTo(JANUARY_DUE);

        await CheckWhileHeldAsync(checks: 1, db => db.Goals.Where(goal => goal.Id == Goal).ExecuteUpdateAsync(set => set.SetProperty(goal => goal.ClosingUpdateId, update), Ct));

        Assert.Empty(await RemindersAsync(Mona));
    }

    [Fact]
    public async Task Quarterly_follows_the_quarters_of_the_goal_year()
    {
        await StartGoalYearInAsync(2);
        await SetCadenceAsync((Goal, StatusCadence.Quarterly));

        await CheckOnAsync(JANUARY_DUE);
        await CheckOnAsync(MARCH_DUE);
        Assert.Empty(await RemindersAsync(Mona));
        await CheckOnAsync(new DateOnly(2027, 4, 29));

        Assert.Equal([new DateOnly(2027, 4, 29)], await DaysAsync(Mona));
    }

    [Fact]
    public async Task Whoever_may_change_the_goal_changes_its_cadence_which_its_activity_records()
    {
        await SetCadenceAsync((Goal, StatusCadence.Quarterly));
        await SetCadenceAsync((Goal, StatusCadence.Quarterly));

        Assert.Equal(StatusCadence.Quarterly, (await Goals(Huda).GetGoalAsync(Goal, Ct)).StatusCadence);
        GoalActivityView entry = Assert.Single(await Goals(Huda).GetActivityAsync(Goal, Ct), item => item.Kind == GoalActivityKind.StatusCadenceChanged);
        Assert.Equal((Mona.Id, StatusCadence.Monthly, StatusCadence.Quarterly), (entry.Actor.Id, entry.FromCadence!.Value, entry.ToCadence!.Value));

        await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => Goals(Omar).SetCadenceAsync(new GoalCadenceForm { GoalId = OrganisationGoal, Cadence = StatusCadence.Off }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusCadence, () => SetCadenceAsync((Goal, (StatusCadence)99)));
    }

    private static string Plain(InboxItemView item) => item.Text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    private void MoveTo(DateOnly day) => Workspace.Server.Clock.SetUtcNow(new DateTimeOffset(day.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero));

    /// <summary>Moves the clock to nine in the morning of <paramref name="day" /> in Riyadh and runs one check of the reminders.</summary>
    private Task CheckOnAsync(DateOnly day)
    {
        MoveTo(day);
        return Workspace.Server.RunCheckAsync<GoalReminderWorker>();
    }

    /// <summary>Runs <paramref name="checks" /> checks of the reminders at once while another change holds the goal's row and makes <paramref name="change" />.</summary>
    private async Task CheckWhileHeldAsync(int checks, Func<HasanaDbContext, Task> change)
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM goals WHERE id = {Goal} FOR NO KEY UPDATE", Ct);
        await change(db);
        Task running = Task.WhenAll(Enumerable.Range(0, checks).Select(_ => Workspace.Server.RunCheckAsync<GoalReminderWorker>()));
        await Task.Delay(HELD, TimeProvider.System, Ct);
        await held.CommitAsync(Ct);
        await running;
    }

    private Task SetCadenceAsync((long GoalId, StatusCadence Cadence) change) => Goals(Mona).SetCadenceAsync(new GoalCadenceForm { GoalId = change.GoalId, Cadence = change.Cadence }, Ct);

    private Task SetPeriodAsync(GoalPeriod period) => GoalsNow(Mona).SetPeriodAsync(new GoalPeriodForm { GoalId = Goal, Period = period }, Ct);

    private async Task StartGoalYearInAsync(int month)
    {
        IOrganisationSettingsService settings = Workspace.Server.Api<IOrganisationSettingsService>(BrowserOf(Workspace.Admin));
        OrganisationSettingsForm form = (await settings.GetAsync(Ct)).ToForm();
        form.GoalYearStartMonth = month;
        await settings.ChangeAsync(form, Ct);
    }

    private Task<long> PostAsync() => UpdatesNow(Mona).PostAsync(Reporting((Goal, GoalStatus.OnTrack)), Ct);

    /// <summary>A browser signed in as <paramref name="member" /> now, whose session the moved clock has not ended.</summary>
    private CookieContainer BrowserOf(TestWorkspace.Member member) => Workspace.Server.CreateSessionBrowser(member.Id);

    private IGoalService GoalsNow(TestWorkspace.Member member) => Workspace.Server.Api<IGoalService>(BrowserOf(member));

    private IGoalStatusUpdateService UpdatesNow(TestWorkspace.Member member) => Workspace.Server.Api<IGoalStatusUpdateService>(BrowserOf(member));

    private Task<TodayView> TodayAsync(TestWorkspace.Member member) => Workspace.Server.Api<IMyWorkService>(BrowserOf(member)).GetTodayAsync(Ct);

    private Task<IReadOnlyList<InboxItemView>> RemindersAsync(TestWorkspace.Member member) => ItemsAsync(member, InboxQueue.AssignedToMe);

    private async Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member, InboxQueue queue) => await Workspace.Server.Api<IInboxService>(BrowserOf(member)).GetItemsAsync(queue, Ct);

    /// <summary>The days <paramref name="member" /> was reminded on, latest first.</summary>
    private async Task<IReadOnlyList<DateOnly>> DaysAsync(TestWorkspace.Member member) => (await RemindersAsync(member)).Select(item => DateOnly.FromDateTime(item.At.UtcDateTime)).ToList();
}
