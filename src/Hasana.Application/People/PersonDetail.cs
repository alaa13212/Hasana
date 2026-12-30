using Hasana.Application.Tasks;
using Hasana.Domain.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.People;

/// <summary>
///     A person's page: who they are, the teams they have a role in by name, and the tasks assigned to them that the reader may read. Those are the open ones, grouped by when
///     they are due with the last assigned first, and those closed in the last 7 days, the last closed first.
/// </summary>
public sealed record PersonDetail(
    long Id,
    string Name,
    bool IsDeactivated,
    IReadOnlyList<PersonTeam> Teams,
    IReadOnlyList<PersonTaskGroup> Groups,
    IReadOnlyList<PersonTaskRow> CompletedThisWeek)
{
    /// <summary>The address the person is written to.</summary>
    public string Email { get; init; } = string.Empty;

    /// <summary>The page of <paramref name="person" /> with what <paramref name="readout" /> read beside them.</summary>
    public static PersonDetail From(Person person, PersonDetailReadout readout) =>
        new(person.Id, person.Name, person.DeactivatedAt is not null, readout.Teams, readout.Groups, readout.CompletedThisWeek) { Email = person.Email };

    /// <summary>The page with what <paramref name="change" /> makes of each list of its tasks, without the groups left empty.</summary>
    public PersonDetail Changing(Func<IReadOnlyList<PersonTaskRow>, IReadOnlyList<PersonTaskRow>> change) => this with
    {
        Groups = Groups.Select(group => group.Holding(change(group.Rows))).Where(group => group.Rows.Count > 0).ToList(),
        CompletedThisWeek = change(CompletedThisWeek),
    };

    /// <summary>The page with the tasks of each group by <paramref name="sort" />.</summary>
    public PersonDetail By(TaskSort sort) => Changing(rows => TaskRowOrder.Sorted(rows, sort));
}
