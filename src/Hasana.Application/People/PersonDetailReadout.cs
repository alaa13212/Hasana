namespace Hasana.Application.People;

/// <summary>What a person's page reads beside the person: their teams, and the tasks assigned to them that the reader may read, open and closed in the last 7 days.</summary>
public sealed record PersonDetailReadout(IReadOnlyList<PersonTeam> Teams, IReadOnlyList<PersonTaskGroup> Groups, IReadOnlyList<PersonTaskRow> CompletedThisWeek);
