using Hasana.Application.Sections;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Tasks to put one after another in a section of a project.</summary>
/// <param name="TaskIds">The ids of the tasks, in the order they get.</param> <param name="Place">The section and what they go beside in it.</param>
internal sealed record TaskHomesMove(long ProjectId, IReadOnlyList<long> TaskIds, INeighbourMove Place);
