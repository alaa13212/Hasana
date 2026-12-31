using Hasana.Application.Filtering;
using Hasana.Domain.People;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Rules;

/// <summary>What there is of the things some Rules name.</summary>
internal sealed record FoundThings
{
    public required HashSet<long> ProjectIds { get; init; }

    /// <summary>The sections there are, each with the id of its project.</summary>
    public required HashSet<(long ProjectId, long SectionId)> Sections { get; init; }

    public required Dictionary<long, Person> People { get; init; }

    /// <summary>The teams that each assigned person is in but as a Guest, retired ones too, by the person's id.</summary>
    public required ILookup<long, Team> TeamsOf { get; init; }

    /// <summary>The id of the team that looks after the Rules of each project or Intake.</summary>
    public required Dictionary<RuleHolder, long> Owners { get; init; }

    /// <summary>The teams there are, retired ones too.</summary>
    public required Dictionary<long, Team> Teams { get; init; }

    /// <summary>The Custom fields of projects that are not deleted, by their ids.</summary>
    public required Dictionary<long, CustomField> Fields { get; init; }

    /// <summary>The Custom fields on the list of any project, of those the Rules of Intakes and people know by name.</summary>
    public required HashSet<NamedField> FieldNames { get; init; }

    public required HashSet<long> OptionIds { get; init; }

    /// <summary>The Tags the Rules' projects list, and for the Rules of Intakes and people those any project does, deleted projects left out.</summary>
    public required HashSet<(long ProjectId, long TagId)> Tags { get; init; }

    /// <summary>The id of the project that owns each task, by the task's id.</summary>
    public required Dictionary<long, long> Tasks { get; init; }

    /// <summary>The ids of the Forms there are, whether or not they take answers now.</summary>
    public required HashSet<long> FormIds { get; init; }

    /// <summary>The ids of the sections there are on people's own My Tasks.</summary>
    public required HashSet<long> MyTaskSectionIds { get; init; }

    /// <summary>The ids of the deliverable kinds there are, whether or not they are offered.</summary>
    public required HashSet<long> KindIds { get; init; }

    /// <summary>What filled each Template role that the Rules of the project made then still name.</summary>
    public required Dictionary<(long ProjectId, long RoleId), RoleFilling> RoleFillings { get; init; }

    /// <summary>The ids of the Template roles there are to name, for the Rules of a project template; null for those of a project, whose Rules name only roles that nobody there could stand in for.</summary>
    public HashSet<long>? RoleIds { get; init; }

    /// <summary>Why a Rule cannot do what <paramref name="use" /> says; null when it can, and for a section or option whose project or Custom field is what is gone.</summary>
    public RuleFaultReason? ReasonAgainst(RuleUse use)
    {
        long id = use.Part.Id;
        return use.Part.Thing switch
        {
            RuleThing.Person => ReasonAgainstPerson(use),
            RuleThing.Section => RemovedUnless(IsSectionThere(use)),
            RuleThing.Option => RemovedUnless(OptionIds.Contains(id) || !IsOnList(use.WithinId ?? 0, use.Holder)),
            RuleThing.Team => Teams.TryGetValue(id, out Team? team) && team.IsRetired ? RuleFaultReason.Retired : RemovedUnless(team is not null),
            RuleThing.Field when use.WrittenKind is not null => RemovedUnless(use.WrittenField is { } field && FieldNames.Contains(field)),
            RuleThing.Field => RemovedUnless(IsOnList(id, use.Holder)),
            RuleThing.Tag => RemovedUnless(use.Holder.ProjectId is { } projectId ? Tags.Contains((projectId, id)) : Tags.Any(listed => listed.TagId == id)),
            RuleThing.Project => RemovedUnless(ProjectIds.Contains(id)),
            RuleThing.Role when RoleIds is { } roleIds => RemovedUnless(roleIds.Contains(id)),
            RuleThing.Role => (RoleFillings.GetValueOrDefault((use.Holder.ProjectId ?? 0, id)), use.Part.Step) switch
            {
                (RoleFilling.Team, RuleStepKind.Conditions or RuleStepKind.Branch) => RuleFaultReason.FilledByTeam,
                (RoleFilling.Team, _) => RuleFaultReason.TeamCannotFollow,
                (RoleFilling.Person, _) => RuleFaultReason.FilledByPerson,
                _ => RuleFaultReason.NotFilled,
            },
            RuleThing.Form => RemovedUnless(FormIds.Contains(id)),
            RuleThing.MyTaskSection => RemovedUnless(MyTaskSectionIds.Contains(id)),
            RuleThing.DeliverableKind => RemovedUnless(KindIds.Contains(id)),
            RuleThing.Task => RemovedUnless(Tasks.TryGetValue(id, out long ownerId) && (!use.Holder.IsProject || ownerId == use.Holder.ProjectId)),
            _ => throw new InvalidOperationException($"No rule thing {use.Part.Thing}."),
        };
    }

    /// <summary>These and what <paramref name="template" />, read with its setup, has under the id of the project that will be made from it.</summary>
    public FoundThings In(ProjectTemplate template)
    {
        List<CustomField> fields = template.OwnFields();
        return this with
        {
            ProjectIds = [.. ProjectIds, ProjectTemplate.NEW_PROJECT_ID],
            Sections = [.. Sections, .. template.Sections.Select(section => (ProjectTemplate.NEW_PROJECT_ID, section.Id))],
            Owners = new Dictionary<RuleHolder, long> { [RuleHolder.OfProject(ProjectTemplate.NEW_PROJECT_ID)] = template.TeamId },
            Fields = fields.ToDictionary(field => field.Id),
            OptionIds = fields.SelectMany(field => field.Options).Select(option => option.Id).ToHashSet(),
            Tags = template.Tags.Select(listed => (ProjectTemplate.NEW_PROJECT_ID, listed.TagId)).ToHashSet(),
            FormIds = [.. FormIds, .. FilterChoice.FormsOf(template).Select(form => form.Id)],
            RoleIds = template.Roles.Select(role => role.Id).ToHashSet(),
        };
    }

    private static RuleFaultReason? RemovedUnless(bool isThere) => isThere ? null : RuleFaultReason.Removed;

    /// <summary>Whether the Custom field is on the list of its project, which for a Rule of a project is that project.</summary>
    private bool IsOnList(long fieldId, RuleHolder holder) => Fields.TryGetValue(fieldId, out CustomField? field) && !field.IsOffList && (!holder.IsProject || field.ProjectId == holder.ProjectId);

    /// <summary>Whether the section <paramref name="use" /> names is there, or the other project it must be in is what is gone.</summary>
    private bool IsSectionThere(RuleUse use)
    {
        if (use.WithinId is not { } withinId)
            return Sections.Any(section => section.SectionId == use.Part.Id);

        return Sections.Contains((withinId, use.Part.Id)) || withinId != use.Holder.ProjectId && !ProjectIds.Contains(withinId);
    }

    /// <summary>As <see cref="ReasonAgainst" />, for a person: one assigned to must be in the team of their seat or in the one that owns the project.</summary>
    private RuleFaultReason? ReasonAgainstPerson(RuleUse use)
    {
        if (!People.TryGetValue(use.Part.Id, out Person? person))
            return RuleFaultReason.Removed;

        if (person.IsDeactivated)
            return RuleFaultReason.Deactivated;

        if (!use.IsAssigned)
            return null;

        List<Team> teams = TeamsOf[use.Part.Id].ToList();
        long ownerId = Owners[use.Holder];
        if (use.IsSeatedIn(teams.Where(team => !team.IsRetired).Select(team => team.Id).ToList(), ownerId))
            return null;

        return use.IsSeatedIn(teams.Select(team => team.Id).ToList(), ownerId) ? RuleFaultReason.Retired : RuleFaultReason.LeftTeam;
    }
}
