using Hasana.Domain.Comments;

namespace Hasana.Domain.Extensions;

/// <summary>Helpers for items with a description.</summary>
public static class DescribedExtensions
{
    /// <summary>Replaces the description with <paramref name="description" />, unless it says the same; whether it changed.</summary>
    public static bool TryDescribe(this IDescribed item, StoredText description)
    {
        if (description.Value == item.Description)
            return false;

        item.Describe(description);
        return true;
    }
}
