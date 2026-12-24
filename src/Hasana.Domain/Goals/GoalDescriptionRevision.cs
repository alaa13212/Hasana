using Hasana.Domain.Activity;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Goals;

/// <summary>The goal description before a <see cref="GoalActivityKind.DescriptionChanged" /> entry and the one after it, as stored.</summary>
[Index(nameof(ActivityId), IsUnique = true)]
public sealed class GoalDescriptionRevision : DescriptionRevisionBase<GoalActivity>;
