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
    };

    [Fact]
    public void Every_part_survives_the_form_the_saved_action_and_the_way_to_the_page()
    {
        foreach (PropertyInfo part in typeof(RuleEffect).GetProperties().Where(property => property.CanWrite))
            Assert.False(Equals(part.GetValue(FULL), part.GetValue(default(RuleEffect))), $"Give {part.Name} a value in {nameof(FULL)}");

        Assert.Equal(FULL, RuleActionForm.From(FULL).ToEffect());
        Assert.Equal(FULL, RuleAction.Of(FULL).Effect);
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
