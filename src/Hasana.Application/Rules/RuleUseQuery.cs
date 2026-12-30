using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Validation;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What the Rules and Forms that use it are asked for: things of one kind that the caller is about to remove.</summary>
public sealed class RuleUseQuery
{
    public RuleThing Thing { get; set; }

    [MaxCount(Refusal.TooManySelected, SelectionLimits.MAX_COUNT)]
    public IReadOnlyList<long> Ids { get; set; } = [];

    /// <summary>The id of the project whose sections, Custom fields or Tags they are; null for things of no project's lists.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The id of the team a person is about to leave; null for one about to be deactivated, and for any other thing.</summary>
    public long? TeamId { get; set; }

    /// <summary>The things of the kind <paramref name="thing" /> with <paramref name="ids" />.</summary>
    public static RuleUseQuery Of(RuleThing thing, params IReadOnlyList<long> ids) => new() { Thing = thing, Ids = ids };

    /// <summary>The same things, on the lists of the project with <paramref name="projectId" />.</summary>
    public RuleUseQuery In(long projectId) => new() { Thing = Thing, Ids = Ids, ProjectId = projectId };

    /// <summary>The person with <paramref name="personId" />, about to leave the team with <paramref name="teamId" />.</summary>
    public static RuleUseQuery Leaving(long teamId, long personId) => new() { Thing = RuleThing.Person, Ids = [personId], TeamId = teamId };
}
