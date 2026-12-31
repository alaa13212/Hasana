namespace Hasana.Infrastructure.DailyChecks;

/// <summary>How many open tasks a person has, how many of them are late, and whether any is due today or later or under a Due date pause.</summary>
internal sealed record MemberFigures(int Total, int Overdue, bool HasFutureDue)
{
    /// <summary>The figures of a person without an open task.</summary>
    public static readonly MemberFigures NONE = new(0, 0, false);
}
