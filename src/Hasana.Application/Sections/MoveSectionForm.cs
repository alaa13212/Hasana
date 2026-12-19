using Hasana.Application.Positions;

namespace Hasana.Application.Sections;

/// <summary>What moving a section asks: the section, the project or task it belongs to, and how many places to move it, negative toward the first.</summary>
public sealed class MoveSectionForm : MoveByPlacesFormBase
{
    /// <summary>The id of the project, or of the task, whose section it is.</summary>
    public long OwnerId { get; set; }

    public long SectionId { get; set; }
}
