using Hasana.Application.MyWork;

namespace Hasana.Infrastructure.MyWork;

/// <summary>A verdict, a decision or the answers to a Wizard round that a save asks for.</summary>
/// <param name="ItemId">Reads, once the save is written, the id of the deliverable, Decision request or Wizard round.</param>
/// <param name="PersonId">The person newly asked; null for everyone the answer is waited for from.</param>
internal readonly record struct NewAsk(OwedKind Kind, Func<long> ItemId, long? PersonId)
{
    /// <summary>Whether only the people asked to act for the team it waits to be routed by are newly asked.</summary>
    public bool IsOfRouters { get; init; }
}
