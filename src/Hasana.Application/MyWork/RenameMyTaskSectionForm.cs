using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.MyWork;

/// <summary>What renaming one of one's own My Tasks sections asks: the section and its new name.</summary>
public sealed class RenameMyTaskSectionForm
{
    public long SectionId { get; set; }

    [ValidDisplayName(Refusal.MissingSectionName)]
    public string Name { get; set; } = string.Empty;
}
