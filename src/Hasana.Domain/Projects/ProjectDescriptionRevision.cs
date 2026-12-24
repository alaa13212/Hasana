using Hasana.Domain.Activity;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>The Project description before a <see cref="ProjectActivityKind.DescriptionChanged" /> entry and the one after it, as stored.</summary>
[Index(nameof(ActivityId), IsUnique = true)]
public sealed class ProjectDescriptionRevision : DescriptionRevisionBase<ProjectActivity>, IWorkRecord;
