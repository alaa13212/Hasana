using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>A Date change just made to a task, with the activity entries it wrote, waiting to be recorded.</summary>
internal sealed record MadeDateChange(TaskItem Task, DateChange Change, IReadOnlyList<TaskActivity> Entries);
