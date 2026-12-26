namespace Hasana.Application.Projects;

/// <summary>What folding or unfolding a section of a project's List for oneself asks.</summary>
public sealed class FoldSectionForm
{
    public long ProjectId { get; set; }

    public long SectionId { get; set; }

    public bool IsFolded { get; set; }
}
