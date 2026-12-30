namespace Hasana.Infrastructure.Rules;

/// <summary>What looking for the route of a task found: the route, or else why there is none.</summary>
internal abstract record FoundRouteBase
{
    private FoundRouteBase()
    {
    }

    /// <summary>The task takes <paramref name="Route" />.</summary>
    public sealed record Chosen(ChosenRoute Route) : FoundRouteBase;

    /// <summary>A condition cannot be read or names something that is gone.</summary>
    public sealed record Gone : FoundRouteBase;

    /// <summary>The task does not pass the Rule's own conditions.</summary>
    public sealed record NotPassed : FoundRouteBase;
}
