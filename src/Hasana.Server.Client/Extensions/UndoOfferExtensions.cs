using Hasana.Server.Client.Undo;

namespace Hasana.Server.Client.Extensions;

/// <summary>Offers to undo a change that the server has yet to answer.</summary>
public static class UndoOfferExtensions
{
    /// <summary>Offers to undo a change at once as <paramref name="expected" /> tells it, then as the server answers it in <paramref name="answering" />; only then when nothing is expected, and not at all once that is null.</summary>
    public static async Task OfferAsync(this IUndoOffers offers, UndoOffer? expected, Task<UndoOffer?> answering)
    {
        if (expected is not null)
            offers.Offer(expected with { Answer = answering });

        if (await answering is { } answered && expected is null)
            offers.Offer(answered);
    }
}
