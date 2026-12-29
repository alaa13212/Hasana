using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Turns the words in square brackets in tasks' names into Tags and Custom field values.</summary>
internal interface ITaskNameLabels
{
    /// <summary>
    ///     Puts on each of <paramref name="tasks" />, at least one and all in the same Homes, the Tags and Dropdown options its name gives in brackets, and takes those brackets out of the name,
    ///     within the open change, whose changes so far it saves. Only what the Homes the caller may read list counts, ignoring case. An option of several fields, a second option of one field
    ///     and a name with nothing else in it stay as written.
    /// </summary>
    Task TakeFromNamesAsync(IReadOnlyList<TaskItem> tasks, CancellationToken cancellationToken);
}
