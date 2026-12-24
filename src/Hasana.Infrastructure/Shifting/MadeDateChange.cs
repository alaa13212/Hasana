using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>A change of a task's dates just made, with the activity entries it wrote, waiting to be recorded.</summary>
/// <param name="Change">The Date change that undoes it; null when it offers no Undo.</param>
internal sealed record MadeDateChange(TaskItem Task, DueDateChange Due, DateChange? Change, IReadOnlyList<TaskActivity> Entries);
