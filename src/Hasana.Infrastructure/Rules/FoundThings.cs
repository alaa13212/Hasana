using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Rules;

/// <summary>What there is of the things some Rules name.</summary>
internal sealed record FoundThings
{
    public required HashSet<long> ProjectIds { get; init; }

    /// <summary>The id of the project of each section, by the section's id.</summary>
    public required Dictionary<long, long> Sections { get; init; }

    public required Dictionary<long, Person> People { get; init; }

    /// <summary>The ids of the teams each assigned person is in but as a Guest, by the person's id.</summary>
    public required ILookup<long, long> TeamsOf { get; init; }

    /// <summary>The id of the team that owns each of the Rules' projects, by the project's id.</summary>
    public required Dictionary<long, long> Owners { get; init; }

    public required HashSet<long> TeamIds { get; init; }

    public required Dictionary<long, CustomField> Fields { get; init; }

    public required HashSet<long> OptionIds { get; init; }

    /// <summary>The Tags the Rules' projects list.</summary>
    public required HashSet<(long ProjectId, long TagId)> Tags { get; init; }

    /// <summary>The id of the project that owns each task, by the task's id.</summary>
    public required Dictionary<long, long> Tasks { get; init; }

    /// <summary>Why a Rule cannot do what <paramref name="use" /> says; null when it can, and for a section or option whose project or Custom field is what is gone.</summary>
    public RuleFaultReason? ReasonAgainst(RuleUse use)
    {
        long id = use.Part.Id;
        return use.Part.Thing switch
        {
            RuleThing.Person => ReasonAgainstPerson(use),
            RuleThing.Section => RemovedUnless(Sections.GetValueOrDefault(id) == use.WithinId || use.WithinId != use.ProjectId && !ProjectIds.Contains(use.WithinId!.Value)),
            RuleThing.Option => RemovedUnless(OptionIds.Contains(id) || !IsOnList(use.WithinId ?? 0, use.ProjectId)),
            RuleThing.Team => RemovedUnless(TeamIds.Contains(id)),
            RuleThing.Field => RemovedUnless(IsOnList(id, use.ProjectId)),
            RuleThing.Tag => RemovedUnless(Tags.Contains((use.ProjectId, id))),
            RuleThing.Project => RemovedUnless(ProjectIds.Contains(id)),
            RuleThing.Task => RemovedUnless(Tasks.GetValueOrDefault(id) == use.ProjectId),
            _ => throw new InvalidOperationException($"No rule thing {use.Part.Thing}."),
        };
    }

    private static RuleFaultReason? RemovedUnless(bool isThere) => isThere ? null : RuleFaultReason.Removed;

    private bool IsOnList(long fieldId, long projectId) => Fields.TryGetValue(fieldId, out CustomField? field) && !field.IsOffList && field.ProjectId == projectId;

    /// <summary>As <see cref="ReasonAgainst" />, for a person: one assigned to must be in the team of their seat or in the one that owns the project.</summary>
    private RuleFaultReason? ReasonAgainstPerson(RuleUse use)
    {
        if (!People.TryGetValue(use.Part.Id, out Person? person))
            return RuleFaultReason.Removed;

        if (person.IsDeactivated)
            return RuleFaultReason.Deactivated;

        if (!use.IsAssigned)
            return null;

        return use.IsSeatedIn(TeamsOf[use.Part.Id].ToList(), Owners[use.ProjectId]) ? null : RuleFaultReason.LeftTeam;
    }
}
