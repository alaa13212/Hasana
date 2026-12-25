using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>One thing a Rule of the project with <paramref name="ProjectId" /> names, and what it needs of it.</summary>
internal readonly record struct RuleUse(long ProjectId, RulePart Part)
{
    /// <summary>The id of the project a section must be in, or of the Custom field an option must be of; null for any other thing.</summary>
    public long? WithinId { get; init; }

    /// <summary>What the Rule itself calls the thing; null where it does not.</summary>
    public string? WrittenName { get; init; }

    /// <summary>Whether tasks are assigned to the person.</summary>
    public bool IsAssigned { get; init; }

    /// <summary>The id of the team the person is assigned in; null for none.</summary>
    public long? SeatTeamId { get; init; }

    /// <summary>Whether the assigned person of a project the team with <paramref name="ownerId" /> owns is where they were assigned, being in the teams with <paramref name="teamIds" />.</summary>
    public bool IsSeatedIn(IReadOnlyCollection<long> teamIds, long ownerId) => SeatTeamId is { } seatId ? teamIds.Contains(seatId) || teamIds.Contains(ownerId) : teamIds.Count > 0;

    /// <summary>A use like this one of the <paramref name="thing" /> with each of <paramref name="ids" />, none for null.</summary>
    public IEnumerable<RuleUse> Each(RuleThing thing, IEnumerable<long?> ids)
    {
        RuleUse any = this;
        return ids.OfType<long>().Select(id => any with { Part = any.Part.About(thing, id) });
    }
}
