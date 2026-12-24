namespace Hasana.Domain.People;

/// <summary>Who made something.</summary>
/// <param name="PersonId">The id of the person, or of the person the agent acted for; null for an Actor that is no person.</param>
public readonly record struct Maker(ActorKind Kind, long? PersonId)
{
    /// <summary>Hasana itself, with nobody behind what happened.</summary>
    public static readonly Maker HASANA = new(ActorKind.Hasana, null);
}
