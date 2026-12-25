using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Rules;

/// <summary>One thing a Rule of <paramref name="Holder" /> names, and what it needs of it.</summary>
internal readonly record struct RuleUse(RuleHolder Holder, RulePart Part)
{
    /// <summary>The id of the project a section must be in, or of the Custom field an option must be of; null for any other thing and for a section of any project.</summary>
    public long? WithinId { get; init; }

    /// <summary>What the Rule itself calls the thing; null where it does not.</summary>
    public string? WrittenName { get; init; }

    /// <summary>The kind of a Custom field that is known by its written name alone; null for any other thing.</summary>
    public CustomFieldKind? WrittenKind { get; init; }

    /// <summary>The Custom field that is known by its written name alone; null for any other thing.</summary>
    public NamedField? WrittenField => this is { WrittenName: { } name, WrittenKind: { } kind } ? new NamedField(name, kind) : null;

    /// <summary>Whether tasks are assigned to the person.</summary>
    public bool IsAssigned { get; init; }

    /// <summary>Where the person is assigned; null when the Rule keeps none.</summary>
    public RuleSeat? Seat { get; init; }

    /// <summary>Whether the assigned person is where they were assigned, being in the teams with <paramref name="teamIds" />, the one with <paramref name="ownerId" /> looking after the Rule: for an Intake, in that team.</summary>
    public bool IsSeatedIn(IReadOnlyCollection<long> teamIds, long ownerId) => Holder.IsIntake ? teamIds.Contains(ownerId) : Seat?.IsHeldIn(teamIds, ownerId) ?? teamIds.Count > 0;

    /// <summary>A use like this one of the <paramref name="thing" /> with each of <paramref name="ids" />, none for null.</summary>
    public IEnumerable<RuleUse> Each(RuleThing thing, IEnumerable<long?> ids)
    {
        RuleUse any = this;
        return ids.OfType<long>().Select(id => any with { Part = any.Part.About(thing, id) });
    }
}
