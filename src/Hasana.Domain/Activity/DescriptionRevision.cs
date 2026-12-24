using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Activity;

/// <summary>The description a task had before a <see cref="ActivityKind.DescriptionChanged" /> entry and the one it had after, as stored.</summary>
[Index(nameof(ActivityId), IsUnique = true)]
public sealed class DescriptionRevision : DescriptionRevisionBase<TaskActivity>, IWorkRecord;
