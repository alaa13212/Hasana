using Hasana.Application.Positions;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What moving a Form or a Rule of a project template among those of its kind asks.</summary>
public sealed class MoveTemplatePartForm : MoveByPlacesFormBase
{
    public long PartId { get; set; }
}
