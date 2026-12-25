using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>The dependent tasks a shift moved and those it left in conflict.</summary>
internal sealed record ShiftList(IReadOnlyList<ShiftedTask> Shifted, IReadOnlyList<KeptTask> Kept)
{
    /// <summary>A shift that reached no dependent.</summary>
    public static readonly ShiftList EMPTY = new([], []);

    /// <summary>The shift as a change of dependencies answers it: undone under <paramref name="ticket" />, if there is one, when any task moved.</summary>
    public DateChangeResult ToResult(DateChangeTicket? ticket) =>
        DateChangeResult.OfShifts(ToReadout(Shifted.Count == 0 ? null : ticket));

    /// <summary>The shift as part of a change that is undone under <paramref name="ticket" />, if there is one.</summary>
    public DateShiftReadout ToReadout(DateChangeTicket? ticket) => new(Shifted, Kept, ticket?.Token, ticket?.ExpiresAt);
}
