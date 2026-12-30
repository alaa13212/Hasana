namespace Hasana.Application.HomePages;

/// <summary>What was counted for several teams, by the id of the team, without those that have none.</summary>
public readonly record struct TeamNumbersReadout(IReadOnlyDictionary<long, TeamTaskCounts> Tasks, IReadOnlyDictionary<long, TeamProjectCounts> ActiveProjects);
