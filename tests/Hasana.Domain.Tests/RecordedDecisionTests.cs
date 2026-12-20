using Hasana.Application.Setup;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Domain.Tests;

public sealed class RecordedDecisionTests
{
    private static readonly DateTimeOffset NOW = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private readonly WorkingCalendar _riyadh = new(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), new FakeTimeProvider(NOW));

    [Fact]
    public void A_decision_taken_on_an_earlier_day_lists_at_the_last_moment_of_that_day_in_the_organisation_time_zone()
    {
        RecordedDecision decision = new();

        decision.DecideOn(new DateOnly(2026, 12, 6), _riyadh);

        Assert.Equal(new DateTimeOffset(2026, 12, 6, 21, 0, 0, TimeSpan.Zero).AddTicks(-1), decision.ListedAt);
    }

    [Fact]
    public void A_decision_taken_today_in_the_organisation_time_zone_lists_now()
    {
        RecordedDecision decision = new();

        decision.DecideOn(new DateOnly(2026, 12, 8), _riyadh);

        Assert.Equal(NOW, decision.ListedAt);
    }
}
