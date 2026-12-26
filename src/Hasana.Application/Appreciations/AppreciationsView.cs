using System.Text.Json.Serialization;

namespace Hasana.Application.Appreciations;

/// <summary>The Appreciations of a task in the order they were given, and whether the reader may give one or change their own.</summary>
public sealed record AppreciationsView(IReadOnlyList<AppreciationView> Given, bool CanGive)
{
    /// <summary>No Appreciations, and none to give.</summary>
    public static readonly AppreciationsView NONE = new([], CanGive: false);

    /// <summary>Whether some that thank the reader are yet to play for them, or the Inbox item that tells the reader of them is New.</summary>
    public bool HasUnseen { get; init; }

    /// <summary>The reader's own; null when they gave none.</summary>
    [JsonIgnore]
    public AppreciationView? Own => Given.FirstOrDefault(appreciation => appreciation.IsOwn);

    /// <summary>The Appreciations <paramref name="given" /> to a task, as <paramref name="reading" /> has them read.</summary>
    public static AppreciationsView Of(IEnumerable<GivenAppreciation> given, AppreciationReading reading)
    {
        List<GivenAppreciation> read = given.ToList();
        List<AppreciationView> views = read.Select(appreciation => AppreciationView.From(appreciation, reading.ReaderId)).ToList();
        return new AppreciationsView(views, reading.Task.MayBeAppreciatedBy(reading.ReaderId, views.Any(view => view.IsOwn)))
        {
            HasUnseen = reading.IsItemNew || read.Any(appreciation => appreciation.IsUnseenBy(reading.ReaderId)),
        };
    }

    /// <summary>The Appreciations with <paramref name="own" /> as the reader's own, in the place of the one they gave before or else last.</summary>
    public AppreciationsView With(AppreciationView own) =>
        this with { Given = Own is null ? [.. Given, own] : Given.Select(given => given.IsOwn ? given.Playing(own.Celebration) : given).ToList() };

    /// <summary>The Appreciations without the reader's own.</summary>
    public AppreciationsView WithoutOwn() => this with { Given = Given.Where(given => !given.IsOwn).ToList() };
}
