using System.Reflection;
using System.Text.Json;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tests;

/// <summary>The parts of what an action does, as they pass from what is chosen to the Rule that is saved and back.</summary>
public sealed class RuleEffectPartsTests
{
    /// <summary>An effect that names every part, each with a value of its own.</summary>
    private static readonly RuleEffect FULL = new(RuleActionKind.AddFollowers, 1, WorkStatus.Done)
    {
        PersonId = 2,
        TeamId = 3,
        Comment = "Hello",
        People = RulePeople.Of([5, 4]),
        Roles = RuleRoles.Requester,
        FieldId = 6,
        Value = new FieldAnswer("Ready", 2.5m, 7),
        TagId = 8,
        Date = RuleDate.Start,
        CountedFrom = RuleDate.Requested,
        Day = new RuleDay(-3, RuleDayUnit.WorkingDays),
        ProjectId = 9,
        NewTasks = RuleNewTasks.Of([new RuleNewTask("Test: {task}", 10, null, new RuleDay(2, RuleDayUnit.Days)), new RuleNewTask("Ship", null, 11, null)]),
    };

    /// <summary>As <see cref="FULL" />, after the section was removed.</summary>
    private static readonly RuleEffect WITHOUT_SECTION = FULL with { SectionId = null, IsSectionGone = true };

    [Fact]
    public void Every_part_survives_the_form_the_saved_action_and_the_way_to_the_page()
    {
        foreach (PropertyInfo part in typeof(RuleEffect).GetProperties().Where(property => property.CanWrite))
            Assert.False(new[] { FULL, WITHOUT_SECTION }.All(effect => Equals(part.GetValue(effect), part.GetValue(default(RuleEffect)))), $"Give {part.Name} a value in {nameof(FULL)}");

        foreach (RuleEffect effect in new[] { FULL, WITHOUT_SECTION })
        {
            Assert.Equal(effect, RuleActionForm.From(effect).ToEffect());
            Assert.Equal(effect, RuleAction.Of(effect).Effect);
            Assert.Equal(effect, JsonSerializer.Deserialize<RuleEffect>(JsonSerializer.Serialize(effect, JsonSerializerOptions.Web), JsonSerializerOptions.Web));
        }
    }

    [Fact]
    public void An_action_that_becomes_another_kind_keeps_nothing_it_named()
    {
        RuleActionForm action = RuleActionForm.From(WITHOUT_SECTION);

        action.Become(RuleActionKind.Assign);

        Assert.Equal(RuleEffect.Of(RuleActionKind.Assign), action.ToEffect());
    }
}
