namespace Hasana.Application.HomePages;

/// <summary>What was counted for several teams: each count by the id of its team, without those of none.</summary>
public readonly record struct TeamNumbersReadout(
    IReadOnlyDictionary<long, int> Open,
    IReadOnlyDictionary<long, int> Late,
    IReadOnlyDictionary<long, int> Completed,
    IReadOnlyDictionary<long, int> InIntake,
    IReadOnlyDictionary<long, int> UnderReview,
    IReadOnlyDictionary<long, int> ActiveProjects);
