using Hasana.Domain.Projects;

namespace Hasana.Domain.Extensions;

/// <summary>The Status cadences to choose from, in the order they are offered.</summary>
public static class StatusCadenceExtensions
{
    /// <summary>The cadences a Delivery project may have.</summary>
    public static readonly IReadOnlyList<StatusCadence> OF_PROJECTS = [StatusCadence.Weekly, StatusCadence.EveryTwoWeeks, StatusCadence.Monthly, StatusCadence.Off];

    /// <summary>The cadences a goal may have.</summary>
    public static readonly IReadOnlyList<StatusCadence> OF_GOALS = [StatusCadence.Weekly, StatusCadence.EveryTwoWeeks, StatusCadence.Monthly, StatusCadence.Quarterly, StatusCadence.Off];
}
