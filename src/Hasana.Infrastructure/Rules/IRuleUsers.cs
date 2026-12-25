namespace Hasana.Infrastructure.Rules;

/// <summary>Finds the Rules that name something.</summary>
internal interface IRuleUsers
{
    /// <summary>The standing Rules that name any of <paramref name="things" />, with their actions, seats and project and where they name them, in the order of their projects and places.</summary>
    Task<IReadOnlyList<RuleUser>> FindAsync(NamedThings things, CancellationToken cancellationToken);
}
