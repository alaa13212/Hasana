using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>The dependent tasks a shift moved and those it left in conflict.</summary>
internal sealed record ShiftList(IReadOnlyList<ShiftedTask> Shifted, IReadOnlyList<KeptTask> Kept)
{
    /// <summary>A shift that reached no dependent.</summary>
    public static readonly ShiftList EMPTY = new([], []);

    /// <summary>The shift as a change of dependencies answers it: undone under <paramref name="ticket" />, if there is one, when any task moved.</summary>
    public DateChangeResult ToResult(DateChangeTicket? ticket) =>
        Shifted.Count == 0
            ? new DateChangeResult { Kept = Kept }
            : new DateChangeResult { Shifted = Shifted, Kept = Kept, UndoToken = ticket?.Token, UndoExpiresAt = ticket?.ExpiresAt };
}
