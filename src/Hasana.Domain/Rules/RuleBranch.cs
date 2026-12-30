namespace Hasana.Domain.Rules;

/// <summary>A Branch of a <see cref="Rule" />: the actions and further Branches a task gets when it is the first of its set to match.</summary>
/// <param name="Position">Where it stands in the whole Rule read from the top, counting from 1; <paramref name="ParentPosition" /> is that of the Branch it is in, null for none.</param>
/// <param name="ConditionsText">The filter a task must pass, written as a page address keeps one; null for Otherwise, which every task passes.</param>
public sealed record RuleBranch(int Position, int? ParentPosition, string? ConditionsText)
{
    /// <summary>What tells the Branch from the others of its Rule through every save, wherever it is moved.</summary>
    public required Guid Id { get; init; }
}
