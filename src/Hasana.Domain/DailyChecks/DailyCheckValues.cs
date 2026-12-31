using Hasana.Domain.Extensions;
using Hasana.Domain.Localisation;
using Hasana.Domain.Slack;

namespace Hasana.Domain.DailyChecks;

/// <summary>What a workspace admin sets of a Daily check: the time of day its report goes out, in the organisation's time zone, the language of the report, whom it mentions, and whom and when it skips. The order of the lists does not matter.</summary>
public sealed record DailyCheckValues(TimeOnly Time, Language Language, MentionReason Reasons)
{
    /// <summary>The reasons a new check mentions people for.</summary>
    public const MentionReason FIRST_REASONS = MentionReason.NoDailyUpdate;

    /// <summary>The members of the channel the report never lists.</summary>
    public IReadOnlyList<ChannelMember> LeftOut { get; init; } = [];

    /// <summary>The names of the emoji that keep whoever has one in their Slack status out of the report.</summary>
    public IReadOnlyList<string> LeaveEmoji { get; init; } = [SlackEmoji.PALM_TREE, SlackEmoji.THERMOMETER_FACE];

    /// <summary>The Skip dates.</summary>
    public IReadOnlyList<DateOnly> SkipDates { get; init; } = [];

    public bool Equals(DailyCheckValues? other) =>
        other is not null && Time == other.Time && Language == other.Language && Reasons == other.Reasons && new Unordered<ChannelMember>(LeftOut) == new Unordered<ChannelMember>(other.LeftOut)
        && new Unordered<string>(LeaveEmoji) == new Unordered<string>(other.LeaveEmoji) && new Unordered<DateOnly>(SkipDates) == new Unordered<DateOnly>(other.SkipDates);

    public override int GetHashCode() => HashCode.Combine(Time, Language, Reasons);

    /// <summary>These settings with only the Skip dates from <paramref name="today" /> on.</summary>
    public DailyCheckValues From(DateOnly today) => this with { SkipDates = SkipDates.Where(date => date >= today).ToArray() };

    /// <summary>These settings with each member left out as <paramref name="known" /> names them.</summary>
    public DailyCheckValues Naming(IReadOnlyCollection<ChannelMember> known) => this with { LeftOut = LeftOut.Select(member => known.FirstOrDefault(member.Equals) ?? member).ToArray() };
}
