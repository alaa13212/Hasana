namespace Hasana.Application.Sections;

/// <summary>What removing a section, or putting a removed one back, asks: the section and the project or task it belongs to.</summary>
public sealed class RemoveSectionForm
{
    /// <summary>The id of the project, or of the task, whose section it is.</summary>
    public long OwnerId { get; set; }

    public long SectionId { get; set; }
}
