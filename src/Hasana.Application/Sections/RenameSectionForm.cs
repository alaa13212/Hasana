using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Sections;

/// <summary>What renaming a section asks: the section, the project or task it belongs to, and its new name.</summary>
public sealed class RenameSectionForm
{
    /// <summary>The id of the project, or of the task, whose section it is.</summary>
    public long OwnerId { get; set; }

    public long SectionId { get; set; }

    [ValidDisplayName(Refusal.MissingSectionName)]
    public string Name { get; set; } = string.Empty;
}
