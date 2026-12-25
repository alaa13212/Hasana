using Hasana.Domain.Comments;

namespace Hasana.Domain.Extensions;

/// <summary>Helpers for items with a description.</summary>
public static class DescribedExtensions
{
    /// <summary>Writes <paramref name="description" /> as saved by <paramref name="turn" />, unless a later save of the same editor stands; whether the description changed.</summary>
    public static bool Describe(this IDescribed item, StoredText description, SaveTurn turn)
    {
        if (turn.IsBefore(item.DescriptionTurn))
            return false;

        if (turn.IsNumbered)
            item.DescriptionTurn = turn;

        if (description.Value == item.Description)
            return false;

        item.Describe(description);
        return true;
    }
}
