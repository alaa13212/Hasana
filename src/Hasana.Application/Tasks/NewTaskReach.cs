using Hasana.Application.People;

namespace Hasana.Application.Tasks;

/// <summary>What a person may give a new task of a project as they add it.</summary>
/// <param name="People">The people they may assign it to, by name.</param>
/// <param name="CanDateAny">Whether they may set the Due date of a task that is not their own.</param>
public sealed record NewTaskReach(IReadOnlyList<PersonSummary> People, bool CanDateAny)
{
    /// <summary>Nobody to assign and no Due date to set.</summary>
    public static readonly NewTaskReach NONE = new([], false);

    /// <summary>The reach for a task that has a day in any case, as the person with <paramref name="makerId" /> adds it: nobody else where they may date their own tasks alone.</summary>
    public NewTaskReach ForDated(long? makerId) => CanDateAny ? this : this with { People = People.Where(person => person.Id == makerId).ToList() };
}
