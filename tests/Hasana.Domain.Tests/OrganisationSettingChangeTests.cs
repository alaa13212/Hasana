using Hasana.Domain.Capacity;
using Hasana.Domain.Organisations;

namespace Hasana.Domain.Tests;

public sealed class OrganisationSettingChangeTests
{
    public static TheoryData<WeeklyCapacityMeasure> Measures => [WeeklyCapacityMeasure.TASK_COUNT, WeeklyCapacityMeasure.OfNumber("Effort"), WeeklyCapacityMeasure.OfDuration("Effort")];

    [Theory]
    [MemberData(nameof(Measures))]
    public void A_recorded_Weekly_capacity_tells_its_measure_with_a_number_and_without(WeeklyCapacityMeasure measure)
    {
        OrganisationSettingChange change = OrganisationSettingChange.OfWeeklyCapacity(new RecordedCapacityChange(measure, null, 40));

        Assert.Equal((measure, measure), (OrganisationSettingChange.MeasureOf(change.From), OrganisationSettingChange.MeasureOf(change.To)));
    }

    [Fact]
    public void The_measure_is_of_the_kind_recorded() =>
        Assert.Equal(WeeklyCapacityMeasure.OfNumber("Effort"), OrganisationSettingChange.MeasureOf(["Effort", "40", nameof(WeeklyCapacityMeasureKind.NumberField)]));
}
