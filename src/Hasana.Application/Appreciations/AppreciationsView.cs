using System.Text.Json.Serialization;

namespace Hasana.Application.Appreciations;

/// <summary>The Appreciations of a task in the order they were given, and whether the reader may give one or change their own.</summary>
public sealed record AppreciationsView(IReadOnlyList<AppreciationView> Given, bool CanGive)
{
    /// <summary>No Appreciations, and none to give.</summary>
    public static readonly AppreciationsView NONE = new([], CanGive: false);

    /// <summary>The reader's own; null when they gave none.</summary>
    [JsonIgnore]
    public AppreciationView? Own => Given.FirstOrDefault(appreciation => appreciation.IsOwn);

    /// <summary>The Appreciations <paramref name="given" /> to a task, as <paramref name="reading" /> has them read.</summary>
    public static AppreciationsView Of(IEnumerable<GivenAppreciation> given, AppreciationReading reading)
    {
        List<AppreciationView> views = given.Select(appreciation => AppreciationView.From(appreciation, reading.ReaderId)).ToList();
        return new AppreciationsView(views, reading.Task.MayBeAppreciatedBy(reading.ReaderId, views.Any(view => view.IsOwn)));
    }
}
