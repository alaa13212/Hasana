namespace Hasana.Server.Client.Dates;

/// <summary>
///     Who a task went to in the change that also moved its dates: <paramref name="PersonName" /> as its assignee, or as its Suggested assignee in the Intake of
///     <paramref name="IntakeTeamName" />. Undo puts back only the dates.
/// </summary>
public sealed record KeptReassignment(string PersonName, string? IntakeTeamName = null);
