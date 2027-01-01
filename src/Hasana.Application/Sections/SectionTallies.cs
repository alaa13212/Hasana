namespace Hasana.Application.Sections;

/// <summary>The tasks of a project counted by section and part, with the days of a Backlog's completion window; <c>WindowDays</c> is null in a Delivery project.</summary>
public sealed record SectionTallies(IReadOnlyList<SectionTally> Tallies, int? WindowDays);

/// <summary>How many tasks of a section, or of none for a null <c>SectionId</c>, are in one part; <c>Part</c> is null for those a Backlog completed before its completion window.</summary>
public sealed record SectionTally(long? SectionId, SectionPart? Part, int Count);
