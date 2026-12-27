using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project's Status cadence as its settings page shows it.</summary>
/// <param name="IsDelivery">Whether the project is a Delivery project; a Backlog has no cadence.</param>
/// <param name="CanEdit">Whether the caller works on the owning team's projects, which lets them change it.</param>
public sealed record StatusCadenceView(StatusCadence Cadence, bool IsDelivery, bool CanEdit)
{
    /// <summary>The cadence of <paramref name="project" /> for a caller who may change it or not as <paramref name="canEdit" /> says.</summary>
    public static StatusCadenceView From(Project project, bool canEdit) => new(project.StatusCadence, project.Kind == ProjectKind.Delivery, canEdit);

    /// <summary>The view with another cadence.</summary>
    public StatusCadenceView With(StatusCadence cadence) => this with { Cadence = cadence };
}
