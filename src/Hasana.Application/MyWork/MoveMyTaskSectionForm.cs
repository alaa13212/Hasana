using Hasana.Application.Positions;

namespace Hasana.Application.MyWork;

/// <summary>What moving one of one's own My Tasks sections asks: the section, and how many places to move it, negative toward the first.</summary>
public sealed class MoveMyTaskSectionForm : MoveByPlacesFormBase
{
    public long SectionId { get; set; }
}
