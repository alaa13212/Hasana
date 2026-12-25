using System.Reflection;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tests;

/// <summary>The parts of a trigger, as they pass from what is chosen to the Rule that is saved and back.</summary>
public sealed class RuleTriggerPartsTests
{
    /// <summary>A trigger that names every part, each with a value of its own.</summary>
    private static readonly RuleTrigger FULL = new(RuleTriggerKind.DateComing, RuleTriggerChoice.Cleared, 1, WorkStatus.Done)
    {
        PersonId = 2,
        TeamId = 3,
        RoleId = 12,
        FieldId = 4,
        OptionId = 5,
        TagId = 6,
        FormId = 7,
        Date = RuleDate.Requested,
        Day = new RuleDay(-7, RuleDayUnit.WorkingDays),
    };

    [Fact]
    public void Every_part_survives_the_form_and_the_saved_rule()
    {
        foreach (PropertyInfo part in typeof(RuleTrigger).GetProperties().Where(property => property.CanWrite))
            Assert.False(Equals(part.GetValue(FULL), part.GetValue(default(RuleTrigger))), $"Give {part.Name} a value in {nameof(FULL)}");

        Rule rule = new();
        rule.StartOn(FULL, DateTimeOffset.UnixEpoch);

        Assert.Equal(FULL, RuleTriggerForm.From(FULL).ToTrigger());
        Assert.Equal(FULL, rule.Trigger);
    }
}
