using System.Text.Json.Serialization;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.Reviews;

/// <summary>What heads a Deliverable among those of its review: its name, or else its kind, or else its place, for which it goes by nothing.</summary>
/// <param name="Number">Its place when that heads it, or which one of its kind without a name it is, from the second on; null for any other.</param>
/// <param name="IsTelling">Whether it has a name or stands beside others; false for one without a name that is alone.</param>
public readonly record struct DeliverableHeading(ExpectedDeliverableName GoesBy, int? Number, bool IsTelling)
{
    /// <summary>Whether its place heads it, for want of a name and a kind.</summary>
    [JsonIgnore]
    public bool IsByPlace => GoesBy is { Name: null, Carries: null };

    /// <summary>What heads each of <paramref name="deliverables" />, all those of a review in their order.</summary>
    public static IReadOnlyList<DeliverableHeading> ListOf(IReadOnlyList<HeadedDeliverable> deliverables)
    {
        Dictionary<(string?, DeliverableCarries?), int> unnamed = [];
        List<DeliverableHeading> headings = [];
        foreach ((string name, (string Name, DeliverableCarries Carries)? kind) in deliverables)
        {
            ExpectedDeliverableName ofKind = ExpectedDeliverableName.Of(string.Empty, kind);
            if (name.Length > 0 && !string.Equals(name, ofKind.Name, StringComparison.OrdinalIgnoreCase))
            {
                headings.Add(new DeliverableHeading(new ExpectedDeliverableName(name, null), null, IsTelling: true));
                continue;
            }

            bool isTelling = name.Length > 0 || deliverables.Count > 1;
            if (kind is null)
            {
                headings.Add(new DeliverableHeading(ofKind, headings.Count + 1, isTelling));
                continue;
            }

            (string?, DeliverableCarries?) key = (ofKind.Name?.ToUpperInvariant(), ofKind.Carries);
            int number = unnamed[key] = unnamed.GetValueOrDefault(key) + 1;
            headings.Add(new DeliverableHeading(ofKind, number > 1 ? number : null, isTelling));
        }

        return headings;
    }

    /// <summary><paramref name="words" />, which are what the Deliverable goes by, with its number if any.</summary>
    public string Numbered(string words) => Number is { } number ? $"{words} {number.ToInvariantString()}" : words;
}
