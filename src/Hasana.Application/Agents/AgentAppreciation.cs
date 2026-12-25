using Hasana.Application.Appreciations;
using Hasana.Domain.Tasks;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>An Appreciation as an agent reads it: the name of the person who gave it and what it plays.</summary>
public sealed record AgentAppreciation(string Name, Celebration Celebration)
{
    /// <summary>The Appreciation that was <paramref name="given" />.</summary>
    public static AgentAppreciation From(GivenAppreciation given) => new(given.Name, given.Celebration);
}
