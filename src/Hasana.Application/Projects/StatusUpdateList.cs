using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project's Status updates, <c>Latest</c> in full and those <c>Earlier</c> newest first.</summary>
public sealed record StatusUpdateList(bool CanPost, StatusUpdateView? Latest, IReadOnlyList<StatusUpdateSummary> Earlier)
{
    /// <summary>Whether the project is Status late: an update is past its due day.</summary>
    public bool IsStatusLate { get; init; }

    /// <summary>The Status updates of <paramref name="project" />, which only a Delivery project takes.</summary>
    public static StatusUpdateList From(Project project, StatusUpdateListReadout readout) =>
        new(readout.CanEdit && project.Kind == ProjectKind.Delivery, readout.Latest, readout.Earlier) { IsStatusLate = readout.IsStatusLate };

    /// <summary>The list without the update with <paramref name="id" />, no update in full when that was the latest.</summary>
    public StatusUpdateList Without(long id) => this with { Latest = Latest?.Summary.Id == id ? null : Latest, Earlier = Earlier.Where(update => update.Id != id).ToList() };
}

/// <summary>A project's Status updates, whether the caller may change the project, and whether it is Status late.</summary>
public readonly record struct StatusUpdateListReadout(bool CanEdit, StatusUpdateView? Latest, IReadOnlyList<StatusUpdateSummary> Earlier, bool IsStatusLate);
