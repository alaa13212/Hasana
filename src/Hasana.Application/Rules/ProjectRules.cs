namespace Hasana.Application.Rules;

/// <summary>The Rules of a project in the order they run, the sections they may name, and whether the reader makes and changes them.</summary>
/// <param name="IsPaused">Whether the Rules wait, the project being completed.</param>
public sealed record ProjectRules(long ProjectId, string ProjectName, bool CanChange, bool IsPaused, IReadOnlyList<RuleSection> Sections, IReadOnlyList<RuleView> Rules);
