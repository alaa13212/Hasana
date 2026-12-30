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
        RoleId = 12,
        Comment = "Hello",
        People = RulePeople.Of([5, 4]),
        RolePeople = RulePeople.Of([14, 13]),
        Roles = RuleRoles.Requester,
        FieldId = 6,
        Value = new FieldAnswer("Ready", 2.5m, 7, new DateOnly(2027, 1, 15), 5400),
        TagId = 8,
        Date = RuleDate.Start,
        CountedFrom = RuleDate.Requested,
        Day = new RuleDay(-3, RuleDayUnit.WorkingDays),
        ProjectId = 9,
        NewTasks = RuleNewTasks.Of([new RuleNewTask("Test: {task}", 10, null, new RuleDay(2, RuleDayUnit.Days)), new RuleNewTask("Ship", null, 11, null)]),
    };

    [Fact]
    public void Every_part_survives_the_form_the_saved_action_and_the_way_to_the_page()
    {
        foreach (PropertyInfo part in typeof(RuleEffect).GetProperties().Where(property => property.CanWrite))
            Assert.False(Equals(part.GetValue(FULL), part.GetValue(default(RuleEffect))), $"Give {part.Name} a value in {nameof(FULL)}");

        Assert.Equal(FULL, RuleActionForm.From(FULL).ToEffect());
        Assert.Equal(FULL, RuleAction.Of(FULL, null).Effect);
        Assert.Equal(FULL, JsonSerializer.Deserialize<RuleEffect>(JsonSerializer.Serialize(FULL, JsonSerializerOptions.Web), JsonSerializerOptions.Web));
    }

    [Fact]
    public void An_action_that_becomes_another_kind_keeps_nothing_it_named()
    {
        RuleActionForm action = RuleActionForm.From(FULL);

        action.Become(RuleActionKind.Assign);

        Assert.Equal(RuleEffect.Of(RuleActionKind.Assign), action.ToEffect());
    }
}
