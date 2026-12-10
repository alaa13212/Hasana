using System.Net;
using Hasana.Application.Calendar;
using Hasana.Application.Setup;
using Hasana.Domain.Calendar;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Organisations;
using Hasana.RemoteService;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class WorkingCalendarTests(PostgresContainer postgres)
{
    private static readonly DayOfWeek[] MONDAY_TO_FRIDAY =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_member_reads_the_organisation_work_week_and_time_zone()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        CookieContainer browser = new();
        await server.Api<ISetupService>(browser).SetUpAsync(SetupTests.Form(), Ct);

        CalendarSettings settings = await server.Api<IWorkingCalendarService>(browser).GetCalendarSettingsAsync(Ct);

        Assert.Equal(SetupForm.DEFAULT_WORK_WEEK, settings.WorkWeek);
        Assert.Equal("Asia/Riyadh", settings.TimeZone);
    }

    [Fact]
    public async Task A_signed_out_caller_is_refused_the_organisation_work_week_and_time_zone()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        await server.Api<ISetupService>().SetUpAsync(SetupTests.Form(), Ct);

        RemoteServiceException refusal = await Assert.ThrowsAsync<RemoteServiceException>(
            () => server.Api<IWorkingCalendarService>(new CookieContainer()).GetCalendarSettingsAsync(Ct));

        Assert.Equal((int)HttpStatusCode.Unauthorized, refusal.StatusCode);
    }

    [Fact]
    public async Task Changing_the_work_week_applies_to_new_calculations_only()
    {
        string database = await postgres.CreateDatabaseAsync();
        await using HasanaServer server = new(database);
        CookieContainer browser = new();
        await server.Api<ISetupService>(browser).SetUpAsync(SetupTests.Form(), Ct);
        IWorkingCalendarService calendars = server.Api<IWorkingCalendarService>(browser);
        WorkingCalendar sundayToThursday = new(await calendars.GetCalendarSettingsAsync(Ct), server.Clock);
        DateOnly dueBeforeTheChange = sundayToThursday.AddWorkingDays(sundayToThursday.Today, 3);

        await ChangeWorkWeekAsync(database, MONDAY_TO_FRIDAY);
        CalendarSettings settingsAfterTheChange = await calendars.GetCalendarSettingsAsync(Ct);
        WorkingCalendar mondayToFriday = new(settingsAfterTheChange, server.Clock);

        Assert.Equal(MONDAY_TO_FRIDAY, settingsAfterTheChange.WorkWeek);
        Assert.Equal(new DateOnly(2026, 12, 13), dueBeforeTheChange);
        Assert.Equal(dueBeforeTheChange, sundayToThursday.AddWorkingDays(sundayToThursday.Today, 3));
        Assert.Equal(new DateOnly(2026, 12, 11), mondayToFriday.AddWorkingDays(mondayToFriday.Today, 3));
    }

    /// <summary>Sets the organisation's work week.</summary>
    private static async Task ChangeWorkWeekAsync(string database, DayOfWeek[] workWeek)
    {
        await using HasanaDbContext db = TestDatabase.Open(database);
        Organisation organisation = await db.Organisations.SingleAsync(Ct);
        organisation.WorkWeek = workWeek;
        await db.SaveChangesAsync(Ct);
    }
}
