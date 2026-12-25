namespace Hasana.Application.HomePages;

/// <summary>Which teams to count for.</summary>
public sealed class TeamNumbersQuery
{
    /// <summary>The ids of the teams; null for the caller's own: those they are more than a guest of, and those below one they lead or dispatch for.</summary>
    public List<long>? TeamIds { get; set; }
}
